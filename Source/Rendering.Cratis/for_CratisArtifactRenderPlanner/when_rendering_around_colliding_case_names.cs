// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_rendering_around_colliding_case_names : a_specification_case_table
{
    async Task Establish() => _loaded = await when_rendering_a_pure_reducer.Load(Source.Replace("case Medium", "case large", StringComparison.Ordinal));

    void Because() => _plan = when_rendering_a_pure_reducer.Plan(_loaded);

    [Fact] void should_render_the_plan() => _plan.Success.ShouldBeTrue();
    [Fact] void should_keep_the_command() => _plan.Artifacts.Any(artifact => artifact.RelativePath.EndsWith("RegisterProject.cs", StringComparison.Ordinal) || artifact.RelativePath.EndsWith("Register.cs", StringComparison.Ordinal)).ShouldBeTrue();
    [Fact] void should_keep_the_other_case() => _plan.Artifacts.Any(artifact => artifact.RelativePath.EndsWith("when_registering_small.cs", StringComparison.Ordinal)).ShouldBeTrue();
    [Fact] void should_render_neither_colliding_case() => _plan.Artifacts.Any(artifact => artifact.RelativePath.EndsWith("when_registering_large.cs", StringComparison.OrdinalIgnoreCase)).ShouldBeFalse();
    [Fact] void should_report_both_specifications_with_the_path() => _plan.Diagnostics.Count(diagnostic => diagnostic.Code == "STAGE-CRATIS-004" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Warning && diagnostic.Message.Contains("when_registering_large.cs", StringComparison.Ordinal)).ShouldEqual(2);
}
#endif
