// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_refusing_a_clock_tone_under_a_configurable_zone
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void should_not_publish_clock_tones_as_if_the_zone_were_fixed(bool strict)
    {
        var model = invoice_model.Compile(a_query_tone_model.Source.Replace("time zone \"Europe/Oslo\"", "time zone configurable default \"Europe/Oslo\"", StringComparison.Ordinal));
        var plan = CratisRendering.Plan(
            model,
            SemanticExecutionPlan.Compile(model).Plan,
            new(ArtifactRenderScopeKind.Application, model.Application.Id),
            new("InvoiceApp", "Invoices") { Strict = strict });

        Assert.Equal(ArtifactRenderOutcome.Refused, plan.Outcome);
        Assert.Empty(plan.Artifacts);
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Artifact == model.Application.Id && diagnostic is
            { Code: "STAGE-ESM-016", Severity: ArtifactRenderDiagnosticSeverity.Error });
    }
}
