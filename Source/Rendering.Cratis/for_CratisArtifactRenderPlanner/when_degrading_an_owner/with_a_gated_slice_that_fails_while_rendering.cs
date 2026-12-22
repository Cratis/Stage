// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner;

public class with_a_gated_slice_that_fails_while_rendering : Specification
{
    const string CommandDescription = "        description \"Registers <project> & name\"\n";
    const string FailingSlice = "    slice StateView ProjectLookup\n";
    ArtifactRenderPlan _plan = null!;
    string _registration = string.Empty;

    void Because()
    {
        // The body of AllProjects cannot be proven while rendering its slice, so the degraded retry omits that slice.
        _plan = new CratisArtifactRenderPlanner().Plan(when_refusing_generated_source_finalization.FinalizerRequest(
            "var nameof = readModels; return nameof;",
            adjust: source =>
            {
                Assert.Contains(CommandDescription, source, StringComparison.Ordinal);
                Assert.Contains(FailingSlice, source, StringComparison.Ordinal);
                return "audience Beta\n" + source
                    .Replace(CommandDescription, CommandDescription + "        available for Beta\n", StringComparison.Ordinal)
                    .Replace(FailingSlice, FailingSlice + "      available for Beta\n", StringComparison.Ordinal);
            }));
        _registration = string.Concat(_plan.Artifacts
            .Where(artifact => artifact.RelativePath.EndsWith("/Availability.cs", StringComparison.Ordinal))
            .Select(artifact => Encoding.UTF8.GetString(artifact.Bytes.AsSpan())));
    }

    [Fact] void should_render_a_degraded_plan() => Assert.True(_plan.Outcome == ArtifactRenderOutcome.Degraded, string.Join("; ", _plan.Diagnostics));
    [Fact] void should_gate_the_command_that_is_still_rendered() => _registration.ShouldContain("RegisterProject.RegisterProject\"");
    [Fact] void should_not_gate_the_omitted_slice() => _registration.ShouldNotContain("ProjectLookup");
}
