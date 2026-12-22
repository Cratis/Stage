// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Validation;
using Cratis.Chronicle;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Commands;
using Cratis.Chronicle.EventSequences;
using Cratis.Chronicle.Identities;
using Microsoft.Extensions.Logging;

using ArcCommandResult = Cratis.Arc.Commands.CommandResult;
using ChronicleSequences = Cratis.Chronicle.Contracts.Sequences;

namespace Cratis.Stage.Runtime;

/// <summary>
/// Appends the events a modeled command produces straight through Chronicle's event sequence contract. The engine has
/// no compiled event types to hand the client SDK — the model's event names are the Chronicle event type identifiers
/// and the payloads are JSON — so the contract is the right level to append at.
/// </summary>
/// <param name="client">The <see cref="IChronicleClient"/> for the running event store.</param>
/// <param name="eventStore">The name of the event store the engine runs against.</param>
/// <param name="logger">The logger used to report a failed append.</param>
public sealed class ProducedEventAppender(IChronicleClient client, StageEventStoreName eventStore, ILogger<ProducedEventAppender> logger) : IAppendProducedEvents, IAppendProducedEventsUnlessCancelled
{
    const uint FirstGeneration = 1;

    /// <inheritdoc/>
    public Task Append(string eventSourceId, IReadOnlyList<ProducedEventPayload> events, IReadOnlyDictionary<string, string> identity) =>
        Append(eventSourceId, events, identity, CancellationToken.None);

    /// <inheritdoc/>
    public async Task Append(string eventSourceId, IReadOnlyList<ProducedEventPayload> events, IReadOnlyDictionary<string, string> identity, CancellationToken cancellationToken)
    {
        if (events.Count == 0)
        {
            return;
        }

        // A cancelled request stops while it waits for the store; once the events are sent, the append runs to its outcome.
        var store = await client.GetEventStore(eventStore.Value).WaitAsync(cancellationToken);
        await store.Connection.Connect().WaitAsync(cancellationToken);
        var accessor = (IChronicleServicesAccessor)store.Connection;
        cancellationToken.ThrowIfCancellationRequested();

        // 18 moved the event source id to the request: every event in a batch append shares it.
        // Tags are request-scoped too, so the batch carries the union of the per-event tags.
        var response = await accessor.Services.Sequences.AppendMany(new ChronicleSequences.AppendManyRequest
        {
            EventStore = store.Name,
            Namespace = EventStoreNamespaceName.Default,
            EventSequenceId = EventSequenceId.Log,
            EventSourceId = eventSourceId,
            CausedBy = CausedBy(identity),
            Tags = [.. events.SelectMany(@event => @event.Tags).Distinct()],
            Events =
            [
                .. events.Select(ToAppend)
            ],
        });
        response.EnsureSuccess();

        var rejection = Rejection(response.Response);
        if (rejection is not null)
        {
            ProducedEventAppenderLogging.ConstraintViolations(
                logger,
                eventSourceId,
                string.Join("; ", rejection.ValidationResults.Select(result => $"{result.ReasonDetail}: {result.Message}")
                    .Concat(rejection.ExceptionMessages)));
            throw ExceptionFor(rejection);
        }
    }

    internal static ArcCommandResult? Rejection(ChronicleSequences.AppendManyResponse response)
    {
        if (response.IsSuccess && !response.HasConstraintViolations && !response.HasConcurrencyViolations && !response.HasErrors &&
            !response.ConstraintViolations.Any() && !response.ConcurrencyViolations.Any() && !response.Errors.Any())
        {
            return null;
        }

        var constraints = response.ConstraintViolations.ToArray();
        var errors = response.Errors.ToArray();
        var validation = constraints
            .Where(violation => !violation.ConstraintName.Equals("SchemaValidation", StringComparison.OrdinalIgnoreCase))
            .Select(violation => ValidationResult.Error(violation.Message, reason: ValidationResultReason.ConstraintViolation, reasonDetail: violation.ConstraintName))
            .ToArray();
        var otherErrors = constraints
            .Where(violation => violation.ConstraintName.Equals("SchemaValidation", StringComparison.OrdinalIgnoreCase))
            .Select(violation => $"{violation.ConstraintName}: {violation.Message}")
            .Concat(errors)
            .Concat(response.ConcurrencyViolations.Select(_ => "Concurrency violation while appending produced events."))
            .ToArray();

        if (validation.Length == 0 && otherErrors.Length == 0)
        {
            otherErrors = ["Chronicle rejected the produced events without a reason."];
        }

        return new ArcCommandResult
        {
            ValidationResults = validation,
            ExceptionMessages = otherErrors
        };
    }

    // A rejected append appended nothing, so the command must not report success. Constraint violations carry their
    // name and message back as a validation failure; every other rejection is an error.
    internal static Exception ExceptionFor(ArcCommandResult rejection)
    {
        if (rejection.ExceptionMessages.Any())
        {
            return new ProducedEventAppendRejected(string.Join("; ", rejection.ExceptionMessages));
        }

        var violations = rejection.ValidationResults.ToArray();
        return new ProducedEventConstraintRejected(ValidationResult.Error(
            string.Join("; ", violations.Select(violation => violation.Message)),
            reason: ValidationResultReason.ConstraintViolation,
            reasonDetail: string.Join(", ", violations.Select(violation => violation.ReasonDetail))));
    }

    static ChronicleSequences.EventToAppend ToAppend(ProducedEventPayload @event)
    {
        return new()
        {
            EventType = new ChronicleSequences.EventType { Id = @event.EventType, Generation = FirstGeneration },
            Content = @event.Content.ToJsonString(),
        };
    }

    // The kernel requires a causing identity on every append. An anonymous caller is genuinely unknown rather than
    // the platform itself acting, so the Unknown sentinel is the honest default.
    static ChronicleSequences.Identity CausedBy(IReadOnlyDictionary<string, string> identity) =>
        new()
        {
            Subject = Value(identity, "subject", Identity.Unknown.Subject),
            Name = Value(identity, "name", Identity.Unknown.Name),
            UserName = Value(identity, "userName", Identity.Unknown.UserName),
        };

    static string Value(IReadOnlyDictionary<string, string> identity, string key, string fallback) =>
        identity.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value) ? value : fallback;
}
