// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Invocations.given;
using Xunit;

namespace Cratis.Stage.Host.Invocations.for_AbilityInvocations;

public class when_a_failed_outcome_is_recorded_with_output : an_invocation_silo
{
    InvocationReconciliation _refused;
    InvocationRecord _after = null!;

    protected override IEnumerable<AbilityDescriptor> Abilities => [Describe("Pay", EffectClass.Once)];

    async Task Because()
    {
        _backend.Behavior = _ => throw new TimeoutException("no answer");
        var admission = await Invocations.Invoke(new("Slack", "Pay", Origin("event 25")));
        await Eventually(async () => (await Invocations.List(InvocationStatus.Stopped)).Count == 1, "the invocation to stop");
        _refused = await Invocations.Reconcile(admission.Record!.Identity, "failed", """{"why":"declined"}""", "alice");
        _after = (await Ledger.Get(admission.Record.Identity))!;
    }

    [Fact] void should_refuse_output_a_failure_cannot_carry() => _refused.ShouldEqual(InvocationReconciliation.OutputNotAllowed);
    [Fact] void should_leave_the_invocation_stopped() => _after.Status.ShouldEqual(InvocationStatus.Stopped);
}
