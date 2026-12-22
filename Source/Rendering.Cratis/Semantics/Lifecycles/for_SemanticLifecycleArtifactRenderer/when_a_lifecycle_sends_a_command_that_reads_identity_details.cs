// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Lifecycles.for_LifecycleAdmission.given;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Lifecycles.for_SemanticLifecycleArtifactRenderer;

public class when_a_lifecycle_sends_a_command_that_reads_identity_details : Specification
{
    ArtifactRenderPlan _plan = null!;

    IEnumerable<string> Refusals => _plan.Diagnostics.Where(diagnostic => diagnostic.Code == "STAGE-LIFECYCLE-010").Select(diagnostic => diagnostic.Message);

    void Because()
    {
        const string Produces = "        produces LateFeeCharged\n          for invoiceId\n";
        const string Event = "      event LateFeeCharged\n";
        if (!a_lifecycle_source.RenderableSource.Contains(Produces + Event, StringComparison.Ordinal)) throw new InvalidOperationException("The renderable lifecycle source no longer has the production this specification turns into an identity detail read.");
        var source = "identity\n  department String from claim \"department\"\n\n" + a_lifecycle_source.RenderableSource
            .Replace(Produces + Event, $"{Produces}          department = $identity.department\n{Event}        department String\n", StringComparison.Ordinal);
        _plan = invoice_model.Plan(invoice_model.Compile(source));
    }

    [Fact] void should_not_render() => _plan.Success.ShouldBeFalse();
    [Fact] void should_refuse_the_state_entry_that_sends_it() => Refusals.Any(message => message.Contains("'ChargeFee' sent when 'InvoiceLifecycle' enters a state reads caller identity details", StringComparison.Ordinal)).ShouldBeTrue();
    [Fact] void should_refuse_the_action_that_sends_it() => Refusals.Any(message => message.Contains("'ChargeFee' sent by 'ChargeLateFee' of workflow 'Collect' reads caller identity details", StringComparison.Ordinal)).ShouldBeTrue();
}
