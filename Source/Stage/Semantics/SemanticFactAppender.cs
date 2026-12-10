// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cratis.Chronicle;
using Cratis.Chronicle.Connections;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Clients;
using Cratis.Chronicle.Contracts.Commands;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.EventSequences;
using Cratis.DependencyInjection;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Runtime;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ChronicleSequences = Cratis.Chronicle.Contracts.Sequences;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Appends one accepted group of semantic facts atomically.
/// </summary>
public interface IAppendSemanticFacts
{
    /// <summary>
    /// Appends the facts with their command occurrence.
    /// </summary>
    /// <param name="facts">The accepted facts.</param>
    /// <param name="occurrence">The shared occurrence metadata.</param>
    /// <returns>The append operation.</returns>
    Task Append(IReadOnlyList<SemanticFact> facts, SemanticCommandOccurrence occurrence);
}

/// <summary>
/// Appends semantic facts only if the event-log tail still matches the durable pre-batch world.
/// The built-in Chronicle appender supports this capability; legacy custom appenders need not implement it.
/// </summary>
public interface IAppendSemanticFactsAtTail
{
    /// <summary>
    /// Appends facts atomically against the expected event-log tail.
    /// </summary>
    /// <param name="facts">The accepted facts.</param>
    /// <param name="occurrence">The shared occurrence metadata.</param>
    /// <param name="expectedTail">The captured tail (ulong.MaxValue for an empty log).</param>
    /// <returns>The append operation.</returns>
    Task Append(IReadOnlyList<SemanticFact> facts, SemanticCommandOccurrence occurrence, ulong expectedTail);
}

/// <summary>
/// Reads Chronicle's event-log tail to distinguish a rejected append from an indeterminate one.
/// </summary>
public interface ISemanticFactTail
{
    /// <summary>
    /// Reads the current Chronicle event-log tail before or after an append.
    /// </summary>
    /// <returns>The sequence number, including the empty-log sentinel.</returns>
    Task<ulong> Tail();
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "This exception is only an internal outcome marker between the fact appender and runtime.")]
internal sealed class SemanticFactTailChanged(ulong actualTail) : Exception("The event-log tail changed outside this session.")
{
    public ulong ActualTail { get; } = actualTail;
}

[IgnoreConvention]
internal sealed class SemanticFactAppender(IChronicleClient client, StageEventStoreName eventStore, SemanticExecutionPlan plan, ILogger<SemanticFactAppender> logger) : IAppendSemanticFacts, IAppendSemanticSettlements, ISemanticFactTail
{
    // The key is only a label when EventSourceId is false; even an identically named fact source does not narrow the lookup.
    const string TailScopeLabel = "__stage:event-log-tail__";

    public SemanticFactAppender(IChronicleClient client, StageEventStoreName eventStore, SemanticExecutionPlan plan)
        : this(client, eventStore, plan, NullLogger<SemanticFactAppender>.Instance)
    {
    }

    public async Task<ulong> Tail()
    {
        var store = await client.GetEventStore(eventStore.Value);
        await store.Connection.Connect();
        var accessor = (IChronicleServicesAccessor)store.Connection;
        var response = await accessor.Services.Sequences.TailSequenceNumber(new ChronicleSequences.TailSequenceNumberRequest
        {
            EventStore = store.Name,
            Namespace = EventStoreNamespaceName.Default,
            EventSequenceId = EventSequenceId.Log
        });
        return response.EnsureSuccess().SequenceNumber;
    }

    // Keep the public, unguarded append contract available for existing consumers.
    public Task Append(IReadOnlyList<SemanticFact> facts, SemanticCommandOccurrence occurrence) => AppendCore(facts, occurrence, null);

    public Task Append(IReadOnlyList<SemanticFact> facts, SemanticCommandOccurrence occurrence, ulong expectedTail) =>
        AppendCore(facts, occurrence, [TailScope(expectedTail)]);

    public Task<bool> Append(IReadOnlyList<SemanticFact> facts, SemanticCommandOccurrence occurrence, ulong expectedTail, SemanticInboxDelivery delivery) =>
        AppendCore(facts, occurrence, [TailScope(expectedTail)], new(Delivery: delivery));

    public async Task<bool> Replay(SemanticInboxDelivery delivery, SemanticCommandOccurrence occurrence)
    {
        var store = await client.GetEventStore(eventStore.Value);
        await store.Connection.Connect();
        if (!SupportsEffectReceipts(store.Connection))
        {
            return false;
        }

        var accessor = (IChronicleServicesAccessor)store.Connection;
        var occurrenceId = delivery.OccurrenceId;
        var receipt = (await accessor.Services.Occurrences.GetEffectReceipt(new()
        {
            EventStore = store.Name,
            Namespace = EventStoreNamespaceName.Default,
            OccurrenceId = occurrenceId,
            EffectKey = SemanticPublicationIntent.CommitEffect
        })).EnsureSuccess();
        if (receipt?.OccurrenceId != occurrenceId)
        {
            return false;
        }

        // A zero-event append needs a scope to reach the receipt lookup. The existing receipt wins even if the log has advanced.
        var replay = Request(store.Name, EventSequenceId.Log, [], occurrence, [TailScope(receipt.LastSequenceNumber ?? ulong.MaxValue)]);
        replay.EffectReceipt = new() { OccurrenceId = occurrenceId, EffectKey = SemanticPublicationIntent.CommitEffect };
        return !await AppendLog(accessor.Services.Sequences, replay);
    }

    /// <summary>
    /// Serializes the values of a fact to the content Chronicle stores for its event.
    /// </summary>
    /// <param name="plan">The plan declaring the event.</param>
    /// <param name="fact">The fact.</param>
    /// <returns>The stored JSON content.</returns>
    internal static string Content(SemanticExecutionPlan plan, SemanticFact fact) => JsonSerializer.Serialize(fact.Values.ToDictionary(
        entry => plan.Events[fact.EventContract].Properties.Single(property => property.Id == entry.TargetProperty).Name,
        entry =>
        {
            var property = plan.Events[fact.EventContract].Properties.Single(candidate => candidate.Id == entry.TargetProperty);
            return SemanticJsonValues.ToObject(entry.Value, property.Type, plan.Model.Application);
        }));

    internal static bool SupportsEffectReceipts(IChronicleConnection connection) =>
        connection is IKernelCapabilities { CapabilitiesAreKnown: true } capabilities &&
        capabilities.Capabilities.Contains(KernelCapabilities.EffectReceipts);

    internal static async Task<bool> HasCompletedSeed(IChronicleConnection connection, string store, string source)
    {
        if (!SupportsEffectReceipts(connection))
        {
            return false;
        }

        var accessor = (IChronicleServicesAccessor)connection;
        var receipt = SeedCompletion(source);
        var response = (await accessor.Services.Occurrences.GetEffectReceipt(new()
        {
            EventStore = store,
            Namespace = EventStoreNamespaceName.Default,
            OccurrenceId = receipt.OccurrenceId,
            EffectKey = receipt.EffectKey
        })).EnsureSuccess();
        return response?.OccurrenceId == receipt.OccurrenceId;
    }

    internal static void ThrowIfRejected(ChronicleSequences.AppendManyResponse result)
    {
        if (ProducedEventAppender.Rejection(result) is { } rejection)
        {
            throw ProducedEventAppender.ExceptionFor(rejection);
        }
    }

    internal Task<bool> AppendSeeds(string source, IReadOnlyList<SemanticFact> facts, SemanticCommandOccurrence occurrence, ulong expectedTail) =>
        AppendCore(facts, occurrence, [TailScope(expectedTail), EmptySourceScope(source)], new(SeedSource: source));

    static Cratis.Chronicle.Contracts.Occurrences.EffectReceipt SeedCompletion(string source) => new()
    {
        OccurrenceId = $"stage-seed:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)))}",
        EffectKey = "publish"
    };

    static ChronicleSequences.EventSourceConcurrencyScope TailScope(ulong expectedTail) => new()
    {
        EventSourceId = TailScopeLabel,
        Scope = new ChronicleSequences.ConcurrencyScope
        {
            EventSourceId = false,
            EventTypes = [],
            SequenceNumber = expectedTail,
            ExpectsNoMatchingEvent = expectedTail == ulong.MaxValue
        }
    };

    static ChronicleSequences.EventSourceConcurrencyScope EmptySourceScope(string source) => new()
    {
        EventSourceId = source,
        Scope = new ChronicleSequences.ConcurrencyScope
        {
            EventSourceId = true,
            EventTypes = [],
            ExpectsNoMatchingEvent = true
        }
    };

    static async Task<bool> AppendLog(ChronicleSequences.IEventSequences sequences, ChronicleSequences.AppendManyForEventSourcesRequest request)
    {
        var result = (await sequences.AppendManyForEventSources(request)).EnsureSuccess();
        if (result.ConcurrencyViolations.FirstOrDefault() is { } violation)
        {
            // Chronicle rejected the entire batch before appending anything; the outcome is known.
            throw new SemanticFactTailChanged(violation.ActualSequenceNumber);
        }

        ThrowIfRejected(result);
        if (result.EffectAlreadyRecorded && result.EffectReceipt is { Response.Length: > 0 } receipt)
        {
            var intent = SemanticPublicationIntent.Parse(receipt.Response);
            await Publish(sequences, intent.OutboxRequest(request.EventStore, receipt.OccurrenceId, request.CausedBy!));
        }

        return !result.EffectAlreadyRecorded;
    }

    static async Task<bool> Publish(ChronicleSequences.IEventSequences sequences, ChronicleSequences.AppendManyForEventSourcesRequest request)
    {
        var result = (await sequences.AppendManyForEventSources(request)).EnsureSuccess();
        ThrowIfRejected(result);
        return !result.EffectAlreadyRecorded;
    }

    async Task<bool> AppendCore(
        IReadOnlyList<SemanticFact> facts,
        SemanticCommandOccurrence occurrence,
        IReadOnlyList<ChronicleSequences.EventSourceConcurrencyScope>? scopes,
        AppendIdentity? identity = null)
    {
        if (facts.Count == 0 && scopes is null)
        {
            return false;
        }

        var store = await client.GetEventStore(eventStore.Value);
        await store.Connection.Connect();
        var accessor = (IChronicleServicesAccessor)store.Connection;

        // A published public event leaves through the outbox: Chronicle refuses it in the event log, and the outbox is what other applications subscribe to.
        var published = facts.Where(fact => SemanticPublicEvents.IsPublished(plan.Events[fact.EventContract])).ToArray();
        var privateFacts = facts.Where(fact => !SemanticPublicEvents.IsPublished(plan.Events[fact.EventContract]) && !SemanticPublicEvents.IsForeign(plan.Events[fact.EventContract])).ToArray();

        var useReceipts = UseEffectReceipts(store.Connection, privateFacts.Length > 0, published.Length > 0, identity);
        ChronicleSequences.AppendManyForEventSourcesRequest? publication = null;

        // The event log decides first: its tail guard is what a concurrent writer trips, and nothing may be published for facts that were never appended.
        if (privateFacts.Length > 0 || scopes is not null)
        {
            var log = Request(store.Name, EventSequenceId.Log, privateFacts, occurrence, scopes);
            if (useReceipts)
            {
                publication = PrepareLogReceipt(log, published, occurrence, identity?.Delivery);
            }

            if (!await AppendLog(accessor.Services.Sequences, log))
            {
                return false;
            }
        }

        if (published.Length == 0)
        {
            return true;
        }

        var request = publication ?? Request(store.Name, EventSequenceId.Outbox, published, occurrence, null);
        if (useReceipts && privateFacts.Length == 0 && identity?.SeedSource is { } seedSource)
        {
            // A public-only seed leaves no history in the log. Chronicle settles the completion
            // receipt with the batch, so a restart does not publish even if the seed changed.
            request.EffectReceipt = SeedCompletion(seedSource);
        }

        var publishedHere = await Publish(accessor.Services.Sequences, request);

        // A relay may already have published this batch; the event log still committed it here.
        return publication?.EffectReceipt is not null || publishedHere;
    }

    bool UseEffectReceipts(IChronicleConnection connection, bool hasPrivateFacts, bool hasPublicFacts, AppendIdentity? identity)
    {
        if (SupportsEffectReceipts(connection))
        {
            return true;
        }

        var hasPublicationIntent = hasPublicFacts && (hasPrivateFacts || identity?.SeedSource is not null);
        if (hasPublicationIntent || identity?.Delivery is not null)
        {
            logger.EffectReceiptsNotAdvertised();
        }

        return false;
    }

    ChronicleSequences.AppendManyForEventSourcesRequest? PrepareLogReceipt(
        ChronicleSequences.AppendManyForEventSourcesRequest log,
        SemanticFact[] published,
        SemanticCommandOccurrence occurrence,
        SemanticInboxDelivery? delivery)
    {
        if (published.Length == 0)
        {
            if (delivery is not null)
            {
                // Even a settlement with no events must survive a restart before the checkpoint.
                log.EffectReceipt = new() { OccurrenceId = delivery.OccurrenceId, EffectKey = SemanticPublicationIntent.CommitEffect };
            }

            return null;
        }

        if (delivery is null && !log.Events.Any())
        {
            return null;
        }

        if (SemanticPublicationIntent.HasProtectedFields(plan, published))
        {
            logger.PublicationContainsProtectedFields();
            return null;
        }

        var request = Request(log.EventStore, EventSequenceId.Outbox, published, occurrence, null);
        var intent = SemanticPublicationIntent.From(request);
        var response = intent.Serialize();
        var responseBytes = Encoding.UTF8.GetByteCount(response);
        if (responseBytes > SemanticPublicationIntent.MaximumResponseBytes)
        {
            logger.PublicationIntentTooLarge(responseBytes, SemanticPublicationIntent.MaximumResponseBytes);
            return request;
        }

        var occurrenceId = delivery?.OccurrenceId ?? SemanticPublicationIntent.NewOccurrenceId();
        log.Causation = [SemanticPublicationIntent.Marker(occurrenceId, occurrence.Occurred)];
        log.EffectReceipt = new() { OccurrenceId = occurrenceId, EffectKey = SemanticPublicationIntent.CommitEffect, Response = response };
        return intent.OutboxRequest(log.EventStore, occurrenceId, log.CausedBy!);
    }

    ChronicleSequences.AppendManyForEventSourcesRequest Request(string storeName, EventSequenceId sequence, IReadOnlyList<SemanticFact> facts, SemanticCommandOccurrence occurrence, IReadOnlyList<ChronicleSequences.EventSourceConcurrencyScope>? scopes) =>
        new()
        {
            EventStore = storeName,
            Namespace = EventStoreNamespaceName.Default,
            EventSequenceId = sequence,
            ConcurrencyScopes = scopes,
            CausedBy = new ChronicleSequences.Identity
            {
                Subject = occurrence.Subject,
                Name = occurrence.Name,
                UserName = occurrence.UserName
            },
            Events = [.. facts.Select(fact => new ChronicleSequences.EventForEventSourceId
            {
                EventSourceId = SemanticJsonValues.ToObject(fact.Destination)?.ToString() ?? string.Empty,
                EventSource = fact.Route?.SourceKind,
                EventSourceType = fact.Route?.SourceKind ?? string.Empty,
                EventStreamType = fact.Route?.StreamKind ?? string.Empty,
                EventStreamId = fact.Route?.StreamId ?? string.Empty,
                EventType = new ChronicleSequences.EventType { Id = SemanticStoredEventNames.Of(plan.Events[fact.EventContract]), Generation = 1 },
                Content = Content(plan, fact),
                Tags = fact.Tags,
                Occurred = (Cratis.Chronicle.Contracts.Primitives.SerializableDateTimeOffset?)occurrence.Occurred ?? new(),
            })]
        };

    sealed record AppendIdentity(string? SeedSource = null, SemanticInboxDelivery? Delivery = null);
}
