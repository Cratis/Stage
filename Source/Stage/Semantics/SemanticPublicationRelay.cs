// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using Cratis.Chronicle;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Commands;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Chronicle.EventSequences;

namespace Cratis.Stage.Semantics;

internal static class SemanticPublicationRelay
{
    internal static async Task Replay(IChronicleServicesAccessor accessor, string store, IReadOnlyList<AppendedEventResponse> history)
    {
        var intents = CommittedIntents(history);
        if (intents.Count == 0)
        {
            return;
        }

        var outbox = (await accessor.Services.Sequences.FromSequenceNumber(new()
        {
            EventStore = store,
            Namespace = EventStoreNamespaceName.Default,
            EventSequenceId = EventSequenceId.Outbox,
            FromEventSequenceNumber = 0
        })).EnsureSuccess();
        var published = outbox.Select(entry => SemanticPublicationIntent.OccurrenceIdOf(entry.Context.Causation)).ToHashSet(StringComparer.Ordinal);
        foreach (var (occurrenceId, causedBy) in intents.Where(intent => !published.Contains(intent.OccurrenceId)))
        {
            await Publish(accessor, store, occurrenceId, causedBy);
        }
    }

    static List<(string OccurrenceId, Identity CausedBy)> CommittedIntents(IReadOnlyList<AppendedEventResponse> history)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var intents = new List<(string, Identity)>();
        foreach (var entry in history)
        {
            if (SemanticPublicationIntent.OccurrenceIdOf(entry.Context.Causation) is { } occurrenceId && seen.Add(occurrenceId))
            {
                intents.Add((occurrenceId, entry.Context.CausedBy));
            }
        }

        return intents;
    }

    static async Task Publish(IChronicleServicesAccessor accessor, string store, string occurrenceId, Identity causedBy)
    {
        var receipt = (await accessor.Services.Occurrences.GetEffectReceipt(new()
        {
            EventStore = store,
            Namespace = EventStoreNamespaceName.Default,
            OccurrenceId = occurrenceId,
            EffectKey = SemanticPublicationIntent.CommitEffect
        })).EnsureSuccess();
        var intent = SemanticPublicationIntent.Parse(receipt?.Response ?? throw new SemanticPublicationIntentUnavailable());

        // The receipt on the outbox append also covers another host publishing after the scan.
        var result = (await accessor.Services.Sequences.AppendManyForEventSources(intent.OutboxRequest(store, occurrenceId, causedBy))).EnsureSuccess();
        SemanticFactAppender.ThrowIfRejected(result);
    }
}

/// <summary>
/// The exception that is thrown when a committed publication intent cannot be read.
/// </summary>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "Only Stage needs to distinguish an unavailable publication intent.")]
internal sealed class SemanticPublicationIntentUnavailable() : InvalidOperationException("A committed publication intent is missing or invalid.");