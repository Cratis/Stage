// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_rendering_around_colliding_slices_and_case_names : a_specification_case_table
{
    const string Slices = "\n    slice StateChange Rename\n      command RenameProject\n        renameId String identifier\n        produces ProjectRenamed\n          for renameId\n      event ProjectRenamed\n    slice StateChange rename\n      command RelabelProject\n        labelId String identifier\n        produces ProjectRelabeled\n          for labelId\n      event ProjectRelabeled\n";

    async Task Establish() => _loaded = await when_rendering_a_pure_reducer.Load(Source.Replace("case Medium", "case large", StringComparison.Ordinal) + Slices);

    void Because() => _plan = when_rendering_a_pure_reducer.Plan(_loaded);

    [Fact] void should_render_a_degraded_plan() => _plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Degraded);
    [Fact] void should_name_the_root_of_each_omitted_slice() => _plan.Degradations.Count(degradation => degradation.Diagnostic.Code == "STAGE-DEGRADE-002" && degradation.Diagnostic.Message.Contains("STAGE-CRATIS-004", StringComparison.Ordinal)).ShouldBeGreaterThan(1);
    [Fact] void should_render_neither_colliding_slice() => _plan.Artifacts.Any(artifact => artifact.RelativePath.StartsWith("Projects/Registration/Rename/", StringComparison.OrdinalIgnoreCase)).ShouldBeFalse();
    [Fact] void should_keep_the_other_case() => _plan.Artifacts.Any(artifact => artifact.RelativePath.EndsWith("when_registering_small.cs", StringComparison.Ordinal)).ShouldBeTrue();
}
#endif
