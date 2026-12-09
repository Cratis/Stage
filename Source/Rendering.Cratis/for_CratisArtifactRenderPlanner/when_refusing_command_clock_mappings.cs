// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticAutomationArtifactRenderer.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_refusing_command_clock_mappings : Specification
{
    [Fact]
    void should_refuse_a_reaction_invocation_without_the_triggering_receipt()
    {
        var source = an_automation.Source.Replace("amount Decimal = amount\n      event Acknowledged", "amount Decimal = amount\n          completedAt DateTime = now\n      event Acknowledged", StringComparison.Ordinal);
        var plan = invoice_model.Plan(invoice_model.Compile(source));
        plan.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldContain("STAGE-ESM-039");
    }

    [Fact]
    void should_still_refuse_an_optional_clock_mapped_event_property()
    {
        var source = when_executing_command_clock_mappings.Source.Replace("refundDueBy Date", "refundDueBy Date optional", StringComparison.Ordinal);
        var plan = invoice_model.Plan(invoice_model.Compile(source));
        plan.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldContain("STAGE-ESM-005");
        plan.Artifacts.ShouldBeEmpty();
    }
}
#endif
