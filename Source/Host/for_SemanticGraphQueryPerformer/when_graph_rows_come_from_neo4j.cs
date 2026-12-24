// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Neo4j;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticGraphQueryPerformer.given;
using Cratis.Stage.Semantics;
using Neo4j.Driver;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticGraphQueryPerformer;

/// <summary>
/// Rows from Neo4j are read after the decision and may belong to another namespace than the recorded state, so both are checked again.
/// </summary>
[PerFactSpecificationLifecycle]
public class when_graph_rows_come_from_neo4j : owned_groups
{
    SemanticRuntime _runtime = null!;
    IGraphSessionFactory _sessions = null!;
    IGraphSession _session = null!;

    async Task Establish()
    {
        _runtime = Runtime();
        await Record("engineering", "alice");
        var record = Substitute.For<IRecord>();
        record[Arg.Any<string>()].Returns("engineering");
        var cursor = Substitute.For<IResultCursor>();
        cursor.FetchAsync().Returns(true, false);
        cursor.Current.Returns(record);
        cursor.GetAsyncEnumerator(Arg.Any<CancellationToken>()).Returns(_ => Records(record));
        _session = Substitute.For<IGraphSession>();
        _session.Namespace.Returns(GraphDatabaseName.DefaultNamespace);
        _session.Run(Arg.Any<string>(), Arg.Any<object?>()).Returns(cursor);
        _sessions = Substitute.For<IGraphSessionFactory>();
        _sessions.Open(Arg.Any<AccessMode>()).Returns(_session);
    }

    [Fact]
    async Task should_answer_the_owner()
    {
        var performer = Performer(_runtime, Request("alice"), _sessions);

        performer.IsAuthorized(Context(performer)).ShouldBeTrue();
        Names(await performer.Perform(Context(performer))).ShouldContainOnly("engineering");
    }

    [Fact]
    async Task should_not_read_rows_for_a_caller_the_state_denies()
    {
        var performer = Performer(_runtime, Request("bob"), _sessions);

        (await Catch.Exception(async () => await performer.Perform(Context(performer)))).ShouldBeOfExactType<SemanticQueryRejected>();
        await _session.DidNotReceiveWithAnyArgs().Run(default!, default);
    }

    [Fact]
    async Task should_discard_the_rows_when_the_state_changes_while_they_are_read()
    {
        var cursor = await _session.Run(string.Empty);
        _session.Run(Arg.Any<string>(), Arg.Any<object?>()).Returns(async _ =>
        {
            await Record("engineering", "bob");
            return cursor;
        });
        var performer = Performer(_runtime, Request("alice"), _sessions);

        (await Catch.Exception(async () => await performer.Perform(Context(performer)))).ShouldBeOfExactType<SemanticQueryRejected>();
    }

    [Theory]
    [InlineData(new[] { "other" }, false)]
    [InlineData(new[] { GraphDatabaseName.DefaultNamespace, "other" }, false)]
    [InlineData(new[] { GraphDatabaseName.DefaultNamespace, GraphDatabaseName.DefaultNamespace, "other" }, true)]
    async Task should_refuse_rows_of_another_namespace_than_the_recorded_state(string[] namespaces, bool reads)
    {
        _session.Namespace.Returns(namespaces[0], namespaces[1..]);
        var http = Request("alice");
        var performer = Performer(_runtime, http, _sessions);

        (await Catch.Exception(async () => await performer.Perform(Context(performer)))).ShouldBeOfExactType<SemanticQueryUnsupported>();
        http.Response.Headers["Stage-Unsupported-Capability"].ToString().ShouldEqual("Authorization");
        await _session.ReceivedWithAnyArgs(reads ? 1 : 0).Run(default!, default);
    }

    static async IAsyncEnumerator<IRecord> Records(IRecord record)
    {
        await Task.CompletedTask;
        yield return record;
    }
}
