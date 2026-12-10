// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Chronicle;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using EventForEventSourceId = Cratis.Chronicle.Contracts.Sequences.EventForEventSourceId;
using EventSequenceId = Cratis.Chronicle.EventSequences.EventSequenceId;
using EventType = Cratis.Chronicle.Contracts.Sequences.EventType;

namespace Cratis.Stage.Semantics;

internal sealed record SemanticPublicationIntent(int Version, IReadOnlyList<SemanticPublicationEvent> Events)
{
    internal const string CommitEffect = "commit";
    internal const int MaximumResponseBytes = 64 * 1024;
    const int CurrentVersion = 1;
    const string PublishEffect = "publish";
    const string MarkerType = "stage-publication";
    const string MarkerPrefix = $"{MarkerType}:";
    const string OccurrenceProperty = "occurrence";

    internal static SemanticPublicationIntent From(AppendManyForEventSourcesRequest request) => new(
        CurrentVersion,
        [.. request.Events.Select(@event => new SemanticPublicationEvent(
            @event.EventSourceId,
            @event.EventSource,
            @event.EventSourceType,
            @event.EventStreamType,
            @event.EventStreamId,
            @event.EventType.Id,
            @event.Content,
            @event.Tags?.ToArray() ?? [],
            @event.Occurred))]);

    internal static SemanticPublicationIntent Parse(string json) =>
        JsonSerializer.Deserialize<SemanticPublicationIntent>(json) is { Version: CurrentVersion, Events.Count: > 0 } intent
            ? intent
            : throw new SemanticPublicationIntentUnavailable();

    internal static string NewOccurrenceId() => $"{MarkerType}:{Guid.NewGuid():N}";

    internal static Causation Marker(string occurrenceId, DateTimeOffset occurred) => new()
    {
        // Chronicle can discard causation properties but retains the type. Store only the opaque receipt identity here.
        Type = $"{MarkerPrefix}{occurrenceId}",
        Occurred = occurred
    };

    internal static string? OccurrenceIdOf(IEnumerable<Causation> causation)
    {
        foreach (var cause in causation)
        {
            if (cause.Type.StartsWith(MarkerPrefix, StringComparison.Ordinal) && cause.Type.Length > MarkerPrefix.Length)
            {
                return cause.Type[MarkerPrefix.Length..];
            }

            // Keep discovering intents committed before the marker moved out of the properties.
            if (cause.Type == MarkerType && cause.Properties.TryGetValue(OccurrenceProperty, out var occurrenceId))
            {
                return occurrenceId;
            }
        }

        return null;
    }

    internal static bool HasProtectedFields(SemanticExecutionPlan plan, IReadOnlyList<SemanticFact> facts)
    {
        var application = plan.Model.Application;
        var visitedTypes = new HashSet<SemanticId>();
        return facts.Any(fact => plan.Events[fact.EventContract].Properties.Any(property => IsProtected(property.Type)));

        bool IsProtected(SemanticTypeReference type) => type.Kind switch
        {
            SemanticTypeReferenceKind.Concept => application.Concepts.Single(concept => concept.Id == type.Target).Compliance is not null,
            SemanticTypeReferenceKind.CompositeType when visitedTypes.Add(type.Target) =>
                application.Types.Single(composite => composite.Id == type.Target).Properties.Any(property => IsProtected(property.Type)),
            _ => false
        };
    }

    internal string Serialize() => JsonSerializer.Serialize(this);

    internal AppendManyForEventSourcesRequest OutboxRequest(string storeName, string occurrenceId, Identity causedBy) => new()
    {
        EventStore = storeName,
        Namespace = EventStoreNamespaceName.Default,
        EventSequenceId = EventSequenceId.Outbox,
        CausedBy = causedBy,
        Causation = [Marker(occurrenceId, Events[0].Occurred)],
        EffectReceipt = new() { OccurrenceId = occurrenceId, EffectKey = PublishEffect },
        Events = [.. Events.Select(@event => new EventForEventSourceId
        {
            EventSourceId = @event.EventSourceId,
            EventSource = @event.EventSource,
            EventSourceType = @event.EventSourceType,
            EventStreamType = @event.EventStreamType,
            EventStreamId = @event.EventStreamId,
            EventType = new EventType { Id = @event.EventType, Generation = 1 },
            Content = @event.Content,
            Tags = @event.Tags,
            Occurred = @event.Occurred
        })]
    };
}

internal sealed record SemanticPublicationEvent(
    string EventSourceId,
    string? EventSource,
    string EventSourceType,
    string EventStreamType,
    string EventStreamId,
    string EventType,
    string Content,
    IReadOnlyList<string> Tags,
    DateTimeOffset Occurred);