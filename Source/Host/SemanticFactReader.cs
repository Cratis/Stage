// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Chronicle;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Chronicle.EventSequences;
using Cratis.DependencyInjection;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using Grpc.Core;
using ProtoBuf.Grpc;

namespace Cratis.Stage.Host;

[IgnoreConvention]
internal sealed class SemanticFactReader(IChronicleClient client, StageEventStoreName eventStore, SemanticExecutionPlan plan) : ISemanticFactReader, ISemanticPersonalFactReader
{
    public async Task<SemanticLogSuffix> Read(ulong from, ulong through)
    {
        var (accessor, stored) = await Fetch(from);

        // A concurrent append beyond the captured tail belongs to the next guarded attempt, not this world.
        var events = stored.Where(@event => @event.Context.SequenceNumber <= through).ToArray();
        EnsureComplete(events, from, through);

        // A suffix read lacks the full history needed to match outside seed events to model seeds by ordinal.
        var evidence = SemanticStorageEvidence.FromStoredSchemas(await SemanticStoredSchemas.Read(accessor, eventStore.Value, plan));
        return Decode(plan, events, from, through, evidence);
    }

    public async Task<ImmutableArray<SemanticFact>> Read(IReadOnlyCollection<SemanticId> events, ulong through, CancellationToken cancellationToken = default)
    {
        var (_, stored) = await Fetch(0, string.Join(',', events.Select(@event => SemanticStoredEventNames.Of(plan.Events[@event]))), cancellationToken);

        // The selected events leave gaps, so completeness cannot be checked here. A restart checks storage and productions; this read only needs the values.
        return
        [
            .. stored
                .Where(@event => @event.Context.SequenceNumber <= through)
                .OrderBy(@event => @event.Context.SequenceNumber)
                .Select(@event => SemanticWorldRebuilder.Fact(plan, @event, exact: false))
        ];
    }

    /// <summary>
    /// Reads a complete suffix of records as facts. Dispatch intents and the events of host extensions are skipped by exact id without being decoded.
    /// </summary>
    /// <param name="plan">The execution plan.</param>
    /// <param name="events">The stored records, ordered by sequence number.</param>
    /// <param name="from">The first sequence number of the suffix.</param>
    /// <param name="through">The last sequence number of the suffix.</param>
    /// <param name="evidence">What is known about how exactly storage kept decimals.</param>
    /// <returns>The facts and the number of records the suffix covered.</returns>
    /// <exception cref="SemanticWorldRebuildRefused">The records are not a complete suffix, or one is not a fact the model can have produced.</exception>
    internal static SemanticLogSuffix Decode(SemanticExecutionPlan plan, IReadOnlyList<AppendedEventResponse> events, ulong from, ulong through, SemanticStorageEvidence evidence)
    {
        EnsureComplete(events, from, through);
        return new(
            [.. events.Where(@event => HostExtensionEvents.IsFact(plan, @event.Context.EventType)).Select(@event => SemanticWorldRebuilder.Fact(plan, @event, evidence: evidence))],
            through - from + 1);
    }

    static void EnsureComplete(IReadOnlyList<AppendedEventResponse> events, ulong from, ulong through)
    {
        if ((ulong)events.Count != through - from + 1 ||
            events.Where((@event, index) => @event.Context.SequenceNumber != from + (ulong)index).Any())
        {
            throw new SemanticWorldRebuildRefused($"The event log cannot be read completely from {from} through {through}.");
        }
    }

    async Task<(IChronicleServicesAccessor Accessor, IEnumerable<AppendedEventResponse> Events)> Fetch(ulong from, string? eventTypeIds = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var store = await client.GetEventStore(eventStore.Value);
            await store.Connection.Connect();
            var accessor = (IChronicleServicesAccessor)store.Connection;
            var request = new FromSequenceNumberRequest
            {
                EventStore = store.Name,
                Namespace = EventStoreNamespaceName.Default,
                EventSequenceId = EventSequenceId.Log,
                FromEventSequenceNumber = from,
                EventTypeIds = eventTypeIds
            };
            var context = cancellationToken.CanBeCanceled ? new CallOptions(cancellationToken: cancellationToken) : default(CallContext);
            var response = await accessor.Services.Sequences.FromSequenceNumber(request, context);

            return (accessor, response.EnsureSuccess());
        }
        catch (Exception exception)
        {
            throw new SemanticFactReadFailed(exception);
        }
    }
}
