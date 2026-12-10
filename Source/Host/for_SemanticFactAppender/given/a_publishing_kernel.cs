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
    protected bool _omitCausationProperties;
    protected bool _requirePagedOutbox;
    protected bool _rejectReadsOfPublishedIntents;
    protected SemanticCommandOccurrence _occurrence = null!;

    internal SemanticFactAppender Appender => new(_client, new StageEventStoreName("Compliance"), _plan);

    void Establish()
    {
        _occurrence = new(DateTimeOffset.UtcNow, "caller", "Caller", "user");
        var occurrences = Substitute.For<IOccurrences>();
        occurrences.GetEffectReceipt(Arg.Any<GetEffectReceiptRequest>()).Returns(call =>
        {
            var request = call.Arg<GetEffectReceiptRequest>();
            if (_rejectReadsOfPublishedIntents && request.EffectKey == "commit" && _receipts.ContainsKey((request.OccurrenceId, "publish")))
            {
                throw new IOException("The completed intent payload must not be needed to restart.");
            }

            return QueryResult<EffectReceiptRecordResponse?>.Success(Guid.Empty, _receipts.TryGetValue((request.OccurrenceId, request.EffectKey), out var content)
                ? new() { OccurrenceId = request.OccurrenceId, Response = content }
                : null);
        });
        Connection.Services = seed_services.WithOccurrences(_contracts, occurrences);
        _contracts.Sequences.TailSequenceNumber(Arg.Any<TailSequenceNumberRequest>()).Returns(call =>
        {
            var isOutbox = call.Arg<TailSequenceNumberRequest>().EventSequenceId == EventSequenceId.Outbox;
            var count = isOutbox ? _outbox.Count : _log.Count;
            if (isOutbox && count == 0)
            {
                PublishAfterSnapshot();
            }

            return QueryResult<EventSequenceTailResponse>.Success(Guid.Empty, new() { SequenceNumber = count == 0 ? ulong.MaxValue : (ulong)(count - 1) });
        });
        _contracts.Sequences.FromSequenceNumber(Arg.Any<FromSequenceNumberRequest>()).Returns(call => Read(call.Arg<FromSequenceNumberRequest>()));
        _contracts.Sequences.Page(Arg.Any<PageRequest>()).Returns(call => ReadPage(call.Arg<PageRequest>()));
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
        if (isOutbox && _requirePagedOutbox)
        {
            throw new IOException("The full outbox exceeds the receive limit.");
        }

        var events = (isOutbox ? _outbox : _log).Where(entry => entry.Context.SequenceNumber >= request.FromEventSequenceNumber).ToArray();
        if (isOutbox)
        {
            PublishAfterSnapshot();
        }

        return QueryResult<IEnumerable<AppendedEventResponse>>.Success(Guid.Empty, events);
    }

    QueryResult<EventSequencePageResponse> ReadPage(PageRequest request)
    {
        if (request.EventSequenceId != EventSequenceId.Outbox || request.Count is <= 0 or > 100)
        {
            throw new IOException("The relay must request a bounded outbox page.");
        }

        var events = _outbox.Where(entry => entry.Context.SequenceNumber >= (request.From ?? 0) && entry.Context.SequenceNumber <= (request.Until ?? ulong.MaxValue))
            .Take(request.Count + 1).ToArray();
        PublishAfterSnapshot();
        return QueryResult<EventSequencePageResponse>.Success(Guid.Empty, new()
        {
            Events = events.Take(request.Count),
            Next = events.Length > request.Count ? events[^1].Context.SequenceNumber : null
        });
    }

    void PublishAfterSnapshot()
    {
        if (_publishDuringOutboxRead && _failedPublication is { } publication)
        {
            // Another host commits the publication after our scan took its snapshot.
            _publishDuringOutboxRead = false;
            Append(publication);
        }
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
                    Causation = !_omitCausationProperties ? request.Causation ?? [] :
                        [.. (request.Causation ?? []).Select(cause => new Causation { Type = cause.Type, Occurred = cause.Occurred })],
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
