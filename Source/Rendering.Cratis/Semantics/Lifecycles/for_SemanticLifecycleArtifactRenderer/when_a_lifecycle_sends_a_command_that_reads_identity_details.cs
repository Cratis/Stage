// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Lifecycles.for_LifecycleAdmission.given;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Lifecycles.for_SemanticLifecycleArtifactRenderer;

public class when_a_lifecycle_sends_a_command_that_reads_identity_details
{
    [Theory]
    [InlineData("identity\n  department String from claim \"department\"\n\n", "$identity.department")]
    [InlineData("", "$identity.id")]
    public void should_refuse_the_state_entry_and_the_action_that_send_it(string declaration, string read)
    {
        const string Produces = "        produces LateFeeCharged\n          for invoiceId\n";
        const string Event = "      event LateFeeCharged\n";
        if (!a_lifecycle_source.RenderableSource.Contains(Produces + Event, StringComparison.Ordinal)) throw new InvalidOperationException("The renderable lifecycle source no longer has the production this specification turns into an identity detail read.");
        var source = declaration + a_lifecycle_source.RenderableSource
            .Replace(Produces + Event, $"{Produces}          department = {read}\n{Event}        department String\n", StringComparison.Ordinal);
        var plan = invoice_model.Plan(invoice_model.Compile(source));
        var refusals = plan.Diagnostics.Where(diagnostic => diagnostic.Code == "STAGE-LIFECYCLE-010").Select(diagnostic => diagnostic.Message).ToArray();

        plan.Success.ShouldBeFalse();
        Assert.Contains(refusals, message => message.Contains("'ChargeFee' sent when 'InvoiceLifecycle' enters a state reads the caller's identity", StringComparison.Ordinal));
        Assert.Contains(refusals, message => message.Contains("'ChargeFee' sent by 'ChargeLateFee' of workflow 'Collect' reads the caller's identity", StringComparison.Ordinal));
    }
}
