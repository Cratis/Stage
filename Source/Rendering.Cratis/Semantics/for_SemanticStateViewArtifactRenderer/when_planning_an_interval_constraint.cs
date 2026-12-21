// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateViewArtifactRenderer;

public class when_planning_an_interval_constraint : Specification
{
    ExecutableSemanticModel _model = null!;
    ArtifactRenderPlan _plan = null!;

    void Establish() => _model = SemanticModelSerializer.Deserialize(IntervalConstraintsCorpus.V73.EsmBytes.AsSpan());

    void Because() => _plan = new CratisArtifactRenderPlanner().Plan(new(
        _model,
        SemanticExecutionPlan.Compile(_model, []).Plan,
        CratisRendering.CreateProfile("IntervalConstraints", new("IntervalConstraints", "IntervalConstraints")),
        new(ArtifactRenderScopeKind.Slice, IntervalSlice().Id)));

    SemanticSlice IntervalSlice() => _model.Application.Modules
        .SelectMany(module => module.Features)
        .SelectMany(Flatten)
        .SelectMany(feature => feature.Slices)
        .First(slice => slice.Constraints.Any(constraint => constraint.Kind == SemanticConstraintKind.NonOverlappingInterval));

    static IEnumerable<SemanticFeature> Flatten(SemanticFeature feature) => feature.Features.SelectMany(Flatten).Prepend(feature);

    [Fact]
    void should_refuse_the_constraint_as_one_chronicle_cannot_realize() => Assert.Contains(
        _plan.Diagnostics,
        diagnostic => diagnostic.Code == "STAGE-ESM-014" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Message.Contains("rejects overlapping intervals", StringComparison.Ordinal));
}
