// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner;

public class with_a_gated_slice_that_fails_while_rendering : Specification
{
    ArtifactRenderPlan _plan = null!;
    string _availability = string.Empty;

    void Because()
    {
        // The gated query body cannot be proven while rendering its slice, so the degraded retry omits that slice. Only the query is
        // gated: a command gate makes the omission's dependency graph incomplete, so that render is refused instead of degraded.
        var request = when_refusing_generated_source_finalization.FinalizerRequest(
            "var nameof = readModels; return nameof;",
            adjust: source => "audience Beta\n" + source
                .Replace("      query AllProjects => ProjectSummary[]\n", "      query AllProjects => ProjectSummary[]\n        available for Beta\n", StringComparison.Ordinal));
        _plan = new CratisArtifactRenderPlanner().Plan(request);
        _availability = _plan.Artifacts.SingleOrDefault(artifact => artifact.RelativePath.EndsWith("Availability.cs", StringComparison.Ordinal)) is { } artifact
            ? System.Text.Encoding.UTF8.GetString(artifact.Bytes.AsSpan())
            : string.Empty;
    }

    [Fact] void should_render_a_degraded_plan() => Assert.True(_plan.Outcome == ArtifactRenderOutcome.Degraded, string.Join("; ", _plan.Diagnostics));
    [Fact] void should_not_gate_the_omitted_read_model() => _availability.Contains("ProjectSummary\"", StringComparison.Ordinal).ShouldBeFalse();
}
