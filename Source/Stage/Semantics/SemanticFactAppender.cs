// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cratis.Chronicle;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Commands;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.EventSequences;
using Cratis.DependencyInjection;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Runtime;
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
internal sealed class SemanticFactAppender(IChronicleClient client, StageEventStoreName eventStore, SemanticExecutionPlan plan) : IAppendSemanticFacts, IAppendSemanticFactsAtTail, ISemanticFactTail
{
    // The key is only a label when EventSourceId is false; even an identically named fact source does not narrow the lookup.
    const string TailScopeLabel = "__stage:event-log-tail__";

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

    internal Task AppendSeeds(string source, IReadOnlyList<SemanticFact> facts, SemanticCommandOccurrence occurrence, ulong expectedTail) =>
        AppendCore(facts, occurrence, [TailScope(expectedTail), EmptySourceScope(source)], seedSource: source);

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

    static async Task AppendLog(ChronicleSequences.IEventSequences sequences, ChronicleSequences.AppendManyForEventSourcesRequest request)
    {
        var result = (await sequences.AppendManyForEventSources(request)).EnsureSuccess();
        if (result.ConcurrencyViolations.FirstOrDefault() is { } violation)
        {
            // Chronicle rejected the entire batch before appending anything; the outcome is known.
            throw new SemanticFactTailChanged(violation.ActualSequenceNumber);
        }

        ThrowIfRejected(result);
    }

    static void ThrowIfRejected(ChronicleSequences.AppendManyResponse result)
    {
        if (ProducedEventAppender.Rejection(result) is { } rejection)
        {
            throw ProducedEventAppender.ExceptionFor(rejection);
        }
    }

    static async Task<ChronicleSequences.AppendManyResponse> PublishSeedsOnce(
        ChronicleSequences.IEventSequences sequences,
        ChronicleSequences.AppendManyForEventSourcesRequest request,
        string source)
    {
        // A public-only seed leaves the log unchanged. Bind each publication to its position in the
        // source's seed group so another host can settle the same append without publishing it again.
        var sourceHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));
        var response = (await sequences.AppendManyOnce(new ChronicleSequences.AppendManyOnceRequest
        {
            EventStore = request.EventStore,
            Namespace = request.Namespace,
            EventSequenceId = request.EventSequenceId,
            CausedBy = request.CausedBy,
            Events = [.. request.Events.Select((@event, index) => new ChronicleSequences.KeyedEventForEventSourceId
            {
                Event = @event,
                IdempotencyKey = string.Create(CultureInfo.InvariantCulture, $"stage-seed:{sourceHash}:{index}")
            })]
        })).EnsureSuccess();

        return new()
        {
            IsSuccess = response.IsSuccess,
            HasConstraintViolations = response.HasConstraintViolations,
            HasConcurrencyViolations = response.HasConcurrencyViolations,
            HasErrors = response.HasErrors,
            ConstraintViolations = response.ConstraintViolations,
            ConcurrencyViolations = response.ConcurrencyViolations,
            Errors = response.Errors
        };
    }

    async Task AppendCore(IReadOnlyList<SemanticFact> facts, SemanticCommandOccurrence occurrence, IReadOnlyList<ChronicleSequences.EventSourceConcurrencyScope>? scopes, string? seedSource = null)
    {
        if (facts.Count == 0 && scopes is null)
        {
            return;
        }

        var store = await client.GetEventStore(eventStore.Value);
        await store.Connection.Connect();
        var accessor = (IChronicleServicesAccessor)store.Connection;

        // A published public event leaves through the outbox: Chronicle refuses it in the event log, and the outbox is what other applications subscribe to.
        var published = facts.Where(fact => SemanticPublicEvents.IsPublished(plan.Events[fact.EventContract])).ToArray();
        var privateFacts = facts.Where(fact => !SemanticPublicEvents.IsPublished(plan.Events[fact.EventContract]) && !SemanticPublicEvents.IsForeign(plan.Events[fact.EventContract])).ToArray();

        // The event log decides first: its tail guard is what a concurrent writer trips, and nothing may be published for facts that were never appended.
        if (privateFacts.Length > 0 || scopes is not null)
        {
            await AppendLog(accessor.Services.Sequences, Request(store.Name, EventSequenceId.Log, privateFacts, occurrence, scopes));
        }

        if (published.Length > 0)
        {
            var request = Request(store.Name, EventSequenceId.Outbox, published, occurrence, null);
            var result = seedSource is not null && privateFacts.Length == 0
                ? await PublishSeedsOnce(accessor.Services.Sequences, request, seedSource)
                : (await accessor.Services.Sequences.AppendManyForEventSources(request)).EnsureSuccess();
            ThrowIfRejected(result);
        }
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
}
