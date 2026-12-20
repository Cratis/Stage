// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using Cratis.Chronicle;
using Cratis.Chronicle.Connections;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Commands;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Chronicle.EventSequences;
using Microsoft.Extensions.Logging;

namespace Cratis.Stage.Semantics;

internal static class SemanticPublicationRelay
{
    const int OutboxPageSize = 100;

    internal static async Task Replay(IChronicleConnection connection, string store, IReadOnlyList<AppendedEventResponse> history, ILogger logger)
    {
        var intents = CommittedIntents(history);
        if (intents.Count == 0)
        {
            return;
        }

        var accessor = (IChronicleServicesAccessor)connection;
        var pending = intents.Select(intent => intent.OccurrenceId).ToHashSet(StringComparer.Ordinal);
        await RemovePublished(accessor.Services.Sequences, store, pending);
        foreach (var (occurrenceId, causedBy) in intents.Where(intent => pending.Contains(intent.OccurrenceId)))
        {
            if (!SemanticFactAppender.SupportsEffectReceipts(connection))
            {
                throw new SemanticPublicationIntentUnavailable();
            }

            var request = await ReadPublication(accessor, store, occurrenceId, causedBy);

            // The receipt on the outbox append also covers another host publishing after the scan.
            await SemanticFactAppender.Publish(accessor.Services.Sequences, request, SemanticAppendDeadline.SystemClock, logger);
        }
    }

    static async Task RemovePublished(IEventSequences sequences, string store, HashSet<string> pending)
    {
        var tail = (await sequences.TailSequenceNumber(new()
        {
            EventStore = store,
            Namespace = EventStoreNamespaceName.Default,
            EventSequenceId = EventSequenceId.Outbox
        })).EnsureSuccess().SequenceNumber;
        if (tail == ulong.MaxValue)
        {
            return;
        }

        ulong? next = 0;
        do
        {
            var page = (await sequences.Page(new()
            {
                EventStore = store,
                Namespace = EventStoreNamespaceName.Default,
                EventSequenceId = EventSequenceId.Outbox,
                From = next,
                Until = tail,
                Count = OutboxPageSize
            })).EnsureSuccess();
            foreach (var entry in page.Events)
            {
                if (SemanticPublicationIntent.OccurrenceIdOf(entry.Context.Causation) is { } occurrenceId)
                {
                    pending.Remove(occurrenceId);
                }
            }

            next = page.Next;
        }
        while (next is not null && pending.Count > 0);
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

    static async Task<AppendManyForEventSourcesRequest> ReadPublication(IChronicleServicesAccessor accessor, string store, string occurrenceId, Identity causedBy)
    {
        var receipt = (await accessor.Services.Occurrences.GetEffectReceipt(new()
        {
            EventStore = store,
            Namespace = EventStoreNamespaceName.Default,
            OccurrenceId = occurrenceId,
            EffectKey = SemanticPublicationIntent.CommitEffect
        })).EnsureSuccess();
        var receipts = new SemanticPublicationIntentReceipts(() => accessor.Services.Occurrences, store, occurrenceId);
        var intent = await receipts.Read(receipt?.Response ?? throw new SemanticPublicationIntentUnavailable());
        return intent.OutboxRequest(store, occurrenceId, causedBy);
    }
}

/// <summary>
/// The exception that is thrown when a committed publication intent cannot be read.
/// </summary>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "Only Stage needs to distinguish an unavailable publication intent.")]
internal sealed class SemanticPublicationIntentUnavailable() : InvalidOperationException("A committed publication intent is missing or invalid.");