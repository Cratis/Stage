// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticChronicleRegistration.given;
using Cratis.Stage.Host.for_SemanticFactAppender.given;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticChronicleRegistration;

public class when_seeding_public_and_private_events : a_seeding_store
{
    SemanticRebuiltWorld _startup = null!;
    SemanticRebuiltWorld _restart = null!;
    SemanticExecutionResult _next = null!;

    void Establish()
    {
        Prepare(
            """
            seed
              for "order-1"
                OrderPacked
                  orderId = "order-1"
            """,
            model: a_translating_application.Translations);

        // Screenplay rejects direct public seeds in authored models; add one at the host boundary.
        var shipped = _plan.Events.Values.Single(contract => contract.Name == "OrderShipped");
        var group = _seeds.Groups.Single();
        var fact = new SemanticFact(shipped.Id, SemanticValue.Text(group.EventSourceId), [new(shipped.Properties.Single().Id, SemanticValue.Text("packed"))]);
        _seeds = _seeds with { Groups = [group with { Facts = [fact, .. group.Facts] }] };
    }

    async Task Because()
    {
        var replay = new SemanticReplayPlan(_plan);
        _startup = await SemanticChronicleRegistration.RegisterAndRebuild(_client, Store, replay, _seeds);

        var privateEvent = _plan.Events.Values.Single(contract => contract.Name == "OrderPacked");
        var logged = _seeds.Groups.Single().Facts.Where(fact => fact.EventContract == privateEvent.Id);
        var history = SemanticSeeds.Stored(_plan, logged, 0, _seeds.Occurred).ToArray();
        _contracts.Sequences.TailSequenceNumber(Arg.Any<TailSequenceNumberRequest>()).Returns(
            QueryResult<EventSequenceTailResponse>.Success(Guid.Empty, new() { SequenceNumber = 0 }));
        _contracts.Sequences.FromSequenceNumber(Arg.Any<FromSequenceNumberRequest>()).Returns(
            QueryResult<IEnumerable<AppendedEventResponse>>.Success(Guid.Empty, history));
        _restart = await SemanticChronicleRegistration.RegisterAndRebuild(_client, Store, replay, _seeds);

        using var runtime = new SemanticRuntime(_plan, new SemanticFactAppender(_client, new StageEventStoreName(Store), _plan), () => _startup);
        _next = await runtime.Execute(
            _plan.Commands.Values.Single(),
            new Dictionary<string, JsonElement> { ["orderId"] = JsonSerializer.SerializeToElement("order-2") },
            new ClaimsPrincipal(),
            new(DateTimeOffset.UtcNow, "caller", "Caller", "user"),
            validateOnly: false);
    }

    [Fact]
    void should_rebuild_the_same_world_and_tail_as_a_restart()
    {
        _startup.Tail.ShouldEqual(0UL);
        _startup.World.Facts.Length.ShouldEqual(1);
        Assert.Equivalent(_restart, _startup, strict: true);
    }

    [Fact] void should_accept_the_next_command() => _next.ShouldBeOfExactType<SemanticAccepted>();
}
