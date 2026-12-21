// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_containing_errors_at_the_nearest_owner;

public class with_an_unsupported_invocation_expectation : an_unsupported_event_request
{
    ArtifactRenderPlan _plan = null!;
    SemanticId _specification;

    void Establish() => ChangeIndependent(slice =>
    {
        var specification = slice.Specifications[0];
        _specification = specification.Id;
        return slice with { Specifications = slice.Specifications.SetItem(0, specification with { ThenInvocations = [new(slice.Commands[0].Id, [])] }) };
    });

    void Because() => _plan = _planner.Plan(_request);

    [Fact] void should_refuse_the_plan() => _plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Refused);

    [Fact]
    void should_record_the_shape_refusal_on_the_specification()
    {
        var refusal = _plan.Diagnostics.Single(diagnostic => diagnostic.Code == "STAGE-ESM-016");
        var owner = _plan.Inventory!.Constructs.Single(construct => construct.RefusalReasons.Contains(refusal));
        (owner.Identity, owner.Kind).ShouldEqual((_specification, ArtifactRenderConstructKind.Specification));
    }
}
