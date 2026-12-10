// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Specifications;
using Cratis.Stage.Host.Invocations.given;
using Xunit;

namespace Cratis.Stage.Host.Invocations.for_AbilityInvocations;

public class when_two_answers_arrive_at_once : an_invocation_silo
{
    InvocationRecord _settled = null!;
    InvocationRecord _ledger = null!;
    InvocationAnswer[] _results = [];

    protected override IEnumerable<AbilityDescriptor> Abilities =>
        [Describe("Ask", EffectClass.Idempotent, "approved", "rejected") with { AnswersLater = true, AnswerExpiresAfter = TimeSpan.FromMinutes(5) }];

    async Task Because()
    {
        _backend.Behavior = _ => Task.FromResult<AbilityResult>(new AbilityAccepted());
        var admission = await Invocations.Invoke(new("Slack", "Ask", Origin("event 54", InvocationOriginKind.WorkflowAction), "{}", "Managers"));
        var identity = admission.Record?.Identity ?? throw new InvalidOperationException("The invocation was not admitted.");
        await Eventually(async () => (await Ledger.Get(identity))?.Status == InvocationStatus.Suspended, "the invocation to wait");
        static ClaimsPrincipal Person(string name) => new(new ClaimsIdentity([new(ClaimTypes.Name, name), new(ClaimTypes.Role, "manager")], "spec"));

        _results = await Task.WhenAll(
            Invocations.Answer(identity, "approved", """{"by":"maria"}""", Person("maria")),
            Invocations.Answer(identity, "rejected", """{"by":"jonas"}""", Person("jonas")));

        await Eventually(() => !_workflows.Settlements.IsEmpty, "the workflow to take its outlet");
        _settled = _workflows.Settlements.Single();
        _ledger = await Ledger.Get(identity) ?? throw new InvalidOperationException("The invocation was not recorded.");
    }

    [Fact] void should_take_exactly_one_answer() => _results.Count(result => result == InvocationAnswer.Answered).ShouldEqual(1);
    [Fact] void should_turn_the_other_away() => _results.Count(result => result is InvocationAnswer.Conflict or InvocationAnswer.NotWaiting).ShouldEqual(1);
    [Fact] void should_deliver_to_the_origin_once() => _workflows.Settlements.Count.ShouldEqual(1);
    [Fact] void should_keep_the_ledger_with_the_delivered_decision() => _ledger.Outcome.ShouldEqual(_settled.Outcome);
    [Fact] void should_keep_the_decider_with_the_delivered_outcome() => _ledger.DecidedBy.ShouldEqual(_settled.Outcome == "approved" ? "maria" : "jonas");
    [Fact] void should_keep_the_payload_with_the_delivered_outcome() => _ledger.Output.ShouldEqual(_settled.Outcome == "approved" ? """{"by":"maria"}""" : """{"by":"jonas"}""");
}
