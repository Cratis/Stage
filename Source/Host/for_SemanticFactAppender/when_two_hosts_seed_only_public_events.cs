// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Chronicle.EventSequences;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

using AppendResult = Cratis.Chronicle.Contracts.Commands.CommandResult<Cratis.Chronicle.Contracts.Sequences.AppendManyResponse>;
using KeyedAppendResult = Cratis.Chronicle.Contracts.Commands.CommandResult<Cratis.Chronicle.Contracts.Sequences.AppendManyOnceResponse>;

namespace Cratis.Stage.Host.for_SemanticFactAppender;

public class when_two_hosts_seed_only_public_events : given.a_translating_application
{
    readonly List<string> _published = [];

    void Establish()
    {
        var bothCheckedTheLog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var logChecks = 0;
        var keys = new HashSet<string>();
        _contracts.Sequences.AppendManyForEventSources(Arg.Any<AppendManyForEventSourcesRequest>()).Returns(async call =>
        {
            var request = call.Arg<AppendManyForEventSourcesRequest>();
            if (request.EventSequenceId == EventSequenceId.Log && Interlocked.Increment(ref logChecks) == 2)
            {
                bothCheckedTheLog.TrySetResult();
            }

            if (request.EventSequenceId == EventSequenceId.Outbox)
            {
                lock (_published)
                {
                    _published.AddRange(request.Events.Select(@event => @event.Content));
                }
            }

            await bothCheckedTheLog.Task.WaitAsync(TimeSpan.FromSeconds(5));
            return AppendResult.Success(Guid.Empty, new() { IsSuccess = true });
        });
        _contracts.Sequences.AppendManyOnce(Arg.Any<AppendManyOnceRequest>()).Returns(call =>
        {
            var request = call.Arg<AppendManyOnceRequest>();
            if (request.EventSequenceId == EventSequenceId.Outbox)
            {
                lock (_published)
                {
                    _published.AddRange(request.Events
                        .Where(@event => string.IsNullOrWhiteSpace(@event.IdempotencyKey) || keys.Add(@event.IdempotencyKey))
                        .Select(@event => @event.Event.Content));
                }
            }

            return KeyedAppendResult.Success(Guid.Empty, new() { IsSuccess = true });
        });
    }

    async Task Because()
    {
        const string source = "order-1";
        var shipped = _plan.Events.Values.Single(contract => contract.Name == "OrderShipped");
        SemanticFact[] seeds = [Seed("packed"), Seed("shipped")];
        var store = new StageEventStoreName("Compliance");
        var first = new SemanticFactAppender(_client, store, _plan);
        var second = new SemanticFactAppender(_client, store, _plan);

        await Task.WhenAll(
            first.AppendSeeds(source, seeds, new(DateTimeOffset.UnixEpoch, "caller", "Caller", "user"), ulong.MaxValue),
            second.AppendSeeds(source, seeds, new(DateTimeOffset.UnixEpoch.AddSeconds(1), "caller", "Caller", "user"), ulong.MaxValue));

        SemanticFact Seed(string status) => new(shipped.Id, SemanticValue.Text(source), [new(shipped.Properties.Single().Id, SemanticValue.Text(status))]);
    }

    [Fact] void should_publish_each_seed_once() => _published.Select(Status).ShouldContainOnly("packed", "shipped");

    static string Status(string content)
    {
        using var json = JsonDocument.Parse(content);
        return json.RootElement.GetProperty("status").GetString()!;
    }
}
