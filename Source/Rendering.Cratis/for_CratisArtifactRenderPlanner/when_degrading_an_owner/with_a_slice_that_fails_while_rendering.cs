// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner;

public class with_a_slice_that_fails_while_rendering : Specification
{
    ArtifactRenderRequest _request = null!;
    SemanticSlice _failing = null!;
    SemanticId[] _failingConstructs = [];
    ArtifactRenderPlan _plan = null!;

    void Establish()
    {
        // The query body names a member 'nameof', which the generated-source finalizer cannot prove while rendering the slice.
        _request = when_refusing_generated_source_finalization.FinalizerRequest("var nameof = readModels; return nameof;");
        _failing = _request.Model.Application.Modules.SelectMany(module => module.Features).SelectMany(feature => feature.Slices).Single(slice => slice.Name == "ProjectLookup");
        _failingConstructs = [.. _failing.ReadModels.Select(model => model.Id), .. _failing.Projections.Select(projection => projection.Id), .. _failing.Queries.Select(query => query.Id)];
    }

    void Because() => _plan = new CratisArtifactRenderPlanner().Plan(_request);

    [Fact] void should_render_a_degraded_plan() => _plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Degraded);
    [Fact] void should_keep_no_errors() => _plan.Diagnostics.Any(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error).ShouldBeFalse();
    [Fact] void should_render_the_independent_slice() => _plan.Artifacts.Any(artifact => artifact.RelativePath.EndsWith("RegisterProject.cs", StringComparison.Ordinal)).ShouldBeTrue();
    [Fact] void should_not_emit_the_failing_slice() => _plan.Artifacts.Any(artifact => artifact.Sources.Any(_failingConstructs.Contains)).ShouldBeFalse();
    [Fact]
    void should_degrade_each_failing_construct_with_the_original_cause() => _failingConstructs.All(construct => _plan.Degradations.Any(degradation =>
        degradation.Diagnostic.Artifact == construct && degradation.Diagnostic.Code == ArtifactRenderDegradationCodes.UnsupportedConstruct &&
        degradation.Diagnostic.Message.Contains("STAGE-CSHARP-IMPORT", StringComparison.Ordinal))).ShouldBeTrue();

    [Fact]
    void should_report_every_omission_in_the_inventory() => _plan.Refusals.Where(refusal => _plan.Inventory!.Constructs.Any(construct => construct.Identity == refusal.Artifact))
        .All(refusal => refusal.Codes.All(code => _plan.Inventory!.Constructs.Single(construct => construct.Identity == refusal.Artifact).Degradations.Any(gap => gap.Evidence.Diagnostic.Code == code)))
        .ShouldBeTrue();
}
