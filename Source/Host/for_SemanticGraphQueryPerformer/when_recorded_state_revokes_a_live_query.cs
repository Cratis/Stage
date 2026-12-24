// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Threading.Channels;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Cratis.Stage.Host.for_SemanticGraphQueryPerformer.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticGraphQueryPerformer;

public class when_recorded_state_revokes_a_live_query : owned_groups
{
    static readonly TimeSpan _deadline = TimeSpan.FromSeconds(10);
    readonly Channel<IEnumerable<DynamicReadModel>> _emissions = Channel.CreateUnbounded<IEnumerable<DynamicReadModel>>();
    IEnumerable<string?> _first = null!;
    Exception? _end;

    async Task Because()
    {
        var runtime = Runtime(delivery: "observable ");
        await Record("engineering", "alice");
        var http = Request("alice");
        var performer = Performer(runtime, http);
        var live = (IObservable<IEnumerable<DynamicReadModel>>)(await performer.Perform(Context(performer)))!;
        using var subscription = live.Subscribe(new Observer(_emissions));
        _first = Names(await Next());

        // The request now names the new owner, who would be let in if a later answer read the caller again.
        http.User = Request("bob").User;
        await Record("engineering", "bob");

        // Reading the log here makes the runtime see the change that was recorded outside it.
        await runtime.ReadModels(_plan.ReadModels.Values.First().Id);

        // A channel completed with an error surfaces it as the inner exception of its closed read.
        _end = (await Catch.Exception(Next))?.InnerException;
    }

    [Fact] void should_answer_while_the_state_allows_the_caller() => _first.ShouldContainOnly("engineering");
    [Fact] void should_end_the_stream_without_another_row() => _end.ShouldBeOfExactType<SemanticQueryRejected>();

    Task<IEnumerable<DynamicReadModel>> Next() => _emissions.Reader.ReadAsync().AsTask().WaitAsync(_deadline);

    sealed class Observer(Channel<IEnumerable<DynamicReadModel>> emissions) : IObserver<IEnumerable<DynamicReadModel>>
    {
        public void OnNext(IEnumerable<DynamicReadModel> value) => emissions.Writer.TryWrite(value);

        public void OnError(Exception error) => emissions.Writer.TryComplete(error);

        public void OnCompleted() => emissions.Writer.TryComplete();
    }
}
