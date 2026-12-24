// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticGraphQueryPerformer.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticGraphQueryPerformer;

public class when_authorizing_with_recorded_state : owned_groups
{
    SemanticRuntime _runtime = null!;
    bool _beforeRecording;

    async Task Establish()
    {
        _runtime = Runtime();
        var performer = Performer(_runtime, Request("alice"));
        _beforeRecording = performer.IsAuthorized(Context(performer));
        await Record("engineering", "alice");
        await Record("sales", "bob");
    }

    [Fact] void should_deny_before_the_state_is_recorded() => _beforeRecording.ShouldBeFalse();

    [Fact]
    async Task should_allow_and_answer_the_owner()
    {
        var performer = Performer(_runtime, Request("alice"));

        performer.IsAuthorized(Context(performer)).ShouldBeTrue();
        Names(await performer.Perform(Context(performer))).ShouldContainOnly("engineering");
    }

    [Theory]
    [InlineData("bob", "engineering")]
    [InlineData(null, "engineering")]
    [InlineData("alice", "sales")]
    [InlineData("alice", "missing")]
    [InlineData("alice", null)]
    async Task should_deny_everyone_else_alike(string? caller, string? group)
    {
        var http = Request(caller);
        var performer = Performer(_runtime, http);

        performer.IsAuthorized(Context(performer, group)).ShouldBeFalse();
        var refusal = await Catch.Exception(async () => await performer.Perform(Context(performer, group)));
        refusal.ShouldBeOfExactType<SemanticQueryRejected>();
        refusal!.Message.ShouldEqual("Caller is not authorized.");
        http.Response.Headers.ShouldBeEmpty();
    }
}
