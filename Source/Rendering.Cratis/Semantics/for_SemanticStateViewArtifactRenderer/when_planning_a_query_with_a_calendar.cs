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

public class when_planning_a_query_with_a_calendar : Specification
{
    ExecutableSemanticModel _model = null!;
    ArtifactRenderPlan _plan = null!;

    void Establish() => _model = SemanticModelSerializer.Deserialize(QueryCalendarsCorpus.V72.EsmBytes.AsSpan());

    void Because() => _plan = new CratisArtifactRenderPlanner().Plan(new(
        _model,
        SemanticExecutionPlan.Compile(_model, []).Plan,
        CratisRendering.CreateProfile("QueryCalendars", new("QueryCalendars", "QueryCalendars")),
        new(ArtifactRenderScopeKind.Application, _model.Application.Id)));

    [Fact] void should_refuse_the_query_naming_its_calendar() => Assert.Contains(
        _plan.Diagnostics,
        diagnostic => diagnostic.Code == "STAGE-ESM-016" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Message.Contains("query calendar", StringComparison.Ordinal));
}
