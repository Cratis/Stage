// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticImplementationAdmission.when_admitting_performers;

public class a_required_argument_after_an_optional_argument : Specification
{
    ArtifactRenderPlan _plan = null!;

    async Task Because()
    {
        var loaded = await when_rendering_a_pure_reducer.Load(given.a_performer.Source("return readModels;", live: false));
        var request = given.a_performer.Request(loaded);
        var requirement = Assert.Single(request.ImplementationRequirements);
        var shape = requirement.QueryShape!;
        var filter = Assert.Single(shape.Arguments);
        var outOfOrder = shape with { Arguments = [filter with { Name = "prefix", IsOptional = true }, filter] };
        _plan = new CratisArtifactRenderPlanner().Plan(request with { ImplementationRequirements = [requirement with { QueryShape = outOfOrder }] });
    }

    [Fact]
    void should_refuse_rather_than_change_the_caller_signature()
    {
        Assert.Equal(ArtifactRenderOutcome.Refused, _plan.Outcome);
        Assert.Contains(_plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-007" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);
    }
}
