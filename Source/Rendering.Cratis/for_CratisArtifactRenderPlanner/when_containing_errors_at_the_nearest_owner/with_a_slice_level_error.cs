// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_containing_errors_at_the_nearest_owner;

public class with_a_slice_level_error : an_unsupported_event_request
{
    ArtifactRenderPlan _plan = null!;
    ArtifactRenderPlan _withoutIdentities = null!;

    void Establish() => ChangeIndependent(slice => slice with { Commands = [], Specifications = [] });

    void Because()
    {
        _plan = _planner.Plan(_request with { SemanticIdentities = [] });
        _withoutIdentities = _planner.Plan(_request with { IdentityCatalog = null, SemanticIdentities = [] });
    }

    [Fact] void should_refuse_without_artifacts() => (_plan.Outcome, _plan.Artifacts.IsEmpty).ShouldEqual((ArtifactRenderOutcome.Refused, true));

    [Fact] void should_keep_the_original_diagnostics() => _plan.Diagnostics.SequenceEqual(_withoutIdentities.Diagnostics).ShouldBeTrue();

    [Fact]
    void should_record_the_slice_error_on_its_feature()
    {
        var feature = _request.Model.Application.Modules.Single(module => module.Name == "Billing").Features.Single();
        var owner = _plan.Inventory!.Constructs.Single(construct => construct.Identity == feature.Id);
        (owner.Kind, owner.Outcome).ShouldEqual((ArtifactRenderConstructKind.Feature, ArtifactRenderOutcome.Refused));
        owner.RefusalReasons.Single(reason => reason.Code == "STAGE-ESM-004").Artifact.ShouldEqual(feature.Slices.Single().Id);
    }
}
