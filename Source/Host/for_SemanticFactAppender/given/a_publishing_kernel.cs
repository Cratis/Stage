// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Occurrences;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Chronicle.Events;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Host.for_SemanticChronicleRegistration.given;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using NSubstitute;
using AppendResult = Cratis.Chronicle.Contracts.Commands.CommandResult<Cratis.Chronicle.Contracts.Sequences.AppendManyResponse>;
using EventSequenceId = Cratis.Chronicle.EventSequences.EventSequenceId;

namespace Cratis.Stage.Host.for_SemanticFactAppender.given;

public class a_publishing_kernel : a_translating_application
{
    readonly Dictionary<(string Occurrence, string Effect), string?> _receipts = [];
    AppendManyForEventSourcesRequest? _failedPublication;

    protected readonly List<AppendedEventResponse> _log = [];
    protected readonly List<AppendedEventResponse> _outbox = [];
    protected bool _failNextPublication;
    protected bool _publishDuringOutboxRead;
    protected SemanticCommandOccurrence _occurrence = null!;

    internal SemanticFactAppender Appender => new(_client, new StageEventStoreName("Compliance"), _plan);

    async Task Establish()
    {
        _occurrence = new(DateTimeOffset.UtcNow, "caller", "Caller", "user");
        var occurrences = Substitute.For<IOccurrences>();
        occurrences.GetEffectReceipt(Arg.Any<GetEffectReceiptRequest>()).Returns(call =>
        {
            var request = call.Arg<GetEffectReceiptRequest>();
            return QueryResult<EffectReceiptRecordResponse?>.Success(Guid.Empty, _receipts.TryGetValue((request.OccurrenceId, request.EffectKey), out var content)
                ? new() { OccurrenceId = request.OccurrenceId, Response = content }
                : null);
        });
        var store = await _client.GetEventStore(new EventStoreName("Compliance"));
        var services = seed_services.WithOccurrences(_contracts, occurrences);
        ((IChronicleServicesAccessor)store.Connection).Services.Returns(services);
        _contracts.Sequences.TailSequenceNumber(Arg.Any<TailSequenceNumberRequest>()).Returns(_ =>
            QueryResult<EventSequenceTailResponse>.Success(Guid.Empty, new() { SequenceNumber = _log.Count == 0 ? ulong.MaxValue : (ulong)(_log.Count - 1) }));
        _contracts.Sequences.FromSequenceNumber(Arg.Any<FromSequenceNumberRequest>()).Returns(call => Read(call.Arg<FromSequenceNumberRequest>()));
        _contracts.Sequences.AppendManyForEventSources(Arg.Any<AppendManyForEventSourcesRequest>()).Returns(call =>
        {
            var request = call.Arg<AppendManyForEventSourcesRequest>();
            if (request.EventSequenceId == EventSequenceId.Outbox && _failNextPublication)
            {
                _failNextPublication = false;
                _failedPublication = request;
                throw new IOException("The outbox append was interrupted before it committed.");
            }

            return Append(request);
        });
    }

    QueryResult<IEnumerable<AppendedEventResponse>> Read(FromSequenceNumberRequest request)
    {
        var isOutbox = request.EventSequenceId == EventSequenceId.Outbox;
        var events = (isOutbox ? _outbox : _log).Where(entry => entry.Context.SequenceNumber >= request.FromEventSequenceNumber).ToArray();
        if (isOutbox && _publishDuringOutboxRead && _failedPublication is { } publication)
        {
            // Another host commits the publication after our scan took its snapshot.
            _publishDuringOutboxRead = false;
            Append(publication);
        }

        return QueryResult<IEnumerable<AppendedEventResponse>>.Success(Guid.Empty, events);
    }

    AppendResult Append(AppendManyForEventSourcesRequest request)
    {
        if (request.EffectReceipt is { } receipt && !_receipts.TryAdd((receipt.OccurrenceId, receipt.EffectKey), receipt.Response))
        {
            return AppendResult.Success(Guid.Empty, new()
            {
                IsSuccess = true,
                EffectAlreadyRecorded = true,
                EffectReceipt = new() { OccurrenceId = receipt.OccurrenceId, Response = _receipts[(receipt.OccurrenceId, receipt.EffectKey)] }
            });
        }

        var events = request.EventSequenceId == EventSequenceId.Outbox ? _outbox : _log;
        foreach (var entry in request.Events)
        {
            events.Add(new()
            {
                Content = entry.Content,
                Context = new()
                {
                    EventType = entry.EventType,
                    EventSourceId = entry.EventSourceId,
                    EventSource = entry.EventSource ?? string.Empty,
                    EventSourceType = entry.EventSourceType.Length == 0 ? EventSourceType.Default : entry.EventSourceType,
                    EventStreamType = entry.EventStreamType.Length == 0 ? EventStreamType.All : entry.EventStreamType,
                    EventStreamId = entry.EventStreamId.Length == 0 ? EventStreamId.Default : entry.EventStreamId,
                    Causation = request.Causation ?? [],
                    CausedBy = request.CausedBy ?? new(),
                    Occurred = entry.Occurred,
                    SequenceNumber = (ulong)events.Count,
                    Tags = entry.Tags ?? []
                }
            });
        }

        return AppendResult.Success(Guid.Empty, new() { IsSuccess = true });
    }
}
