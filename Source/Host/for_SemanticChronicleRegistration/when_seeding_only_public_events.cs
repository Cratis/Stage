// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Chronicle.EventSequences;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticChronicleRegistration.given;
using Cratis.Stage.Host.for_SemanticFactAppender.given;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticChronicleRegistration;

public class when_seeding_only_public_events : a_seeding_store
{
    SemanticRebuiltWorld _startup = null!;
    SemanticRebuiltWorld _restart = null!;
    SemanticExecutionResult _next = null!;
    string[] _published = [];

    void Establish()
    {
        Prepare(string.Empty, model: a_translating_application.Translations);

        // Screenplay rejects direct public seeds in authored models; supply one at the host boundary.
        var shipped = _plan.Events.Values.Single(contract => contract.Name == "OrderShipped");
        var fact = new SemanticFact(shipped.Id, SemanticValue.Text("order-1"), [new(shipped.Properties.Single().Id, SemanticValue.Text("packed"))]);
        _seeds = new([new("order-1", [fact])], []);
    }

    async Task Because()
    {
        var replay = new SemanticReplayPlan(_plan);
        _startup = await SemanticChronicleRegistration.RegisterAndRebuild(_client, Store, replay, _seeds);
        _published = [.. _appends.Where(append => append.EventSequenceId == EventSequenceId.Outbox).SelectMany(append => append.Events).Select(@event => @event.EventType.Id)];

        // A completed outbox-only seed has no log records and is no longer pending on restart.
        _restart = await SemanticChronicleRegistration.RegisterAndRebuild(_client, Store, replay, SemanticSeedPlan.Empty);

        using var runtime = new SemanticRuntime(_plan, new SemanticFactAppender(_client, new StageEventStoreName(Store), _plan), () => _startup);
        _next = await runtime.Execute(
            _plan.Commands.Values.Single(),
            new Dictionary<string, JsonElement> { ["orderId"] = JsonSerializer.SerializeToElement("order-2") },
            new ClaimsPrincipal(),
            new(DateTimeOffset.UtcNow, "caller", "Caller", "user"),
            validateOnly: false);
    }

    [Fact]
    void should_rebuild_the_same_empty_world_and_tail_as_a_restart()
    {
        _startup.Tail.ShouldEqual(ulong.MaxValue);
        _startup.World.Facts.ShouldBeEmpty();
        Assert.Equivalent(_restart, _startup, strict: true);
    }

    [Fact] void should_deliver_the_seed_to_the_outbox() => _published.ShouldContainOnly("OrderShipped");
    [Fact] void should_accept_the_next_command() => _next.ShouldBeOfExactType<SemanticAccepted>();
}
