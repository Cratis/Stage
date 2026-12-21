// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_containing_errors_at_the_nearest_owner;

// The fixture's event property has an undefined type kind, which admission never reaches; enrichment must not re-check it.
public class with_default_implementation_requirements : an_unsupported_event_request
{
    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = _planner.Plan(_request with { ImplementationRequirements = default });

    [Fact] void should_keep_the_missing_envelope_refusal() => _plan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "STAGE-ESM-020" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);
    [Fact] void should_not_publish_artifacts() => (_plan.CanPublishArtifacts, _plan.Artifacts.IsEmpty).ShouldEqual((false, true));

    [Fact]
    void should_record_the_refusal_on_the_application()
    {
        var owner = _plan.Inventory!.Constructs.Single(construct => construct.RefusalReasons.Any(reason => reason.Code == "STAGE-ESM-020"));
        owner.Identity.ShouldEqual(_request.Model.Application.Id);
    }
}
