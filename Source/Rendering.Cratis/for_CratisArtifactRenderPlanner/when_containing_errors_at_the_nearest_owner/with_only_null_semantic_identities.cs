// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_containing_errors_at_the_nearest_owner;

public class with_only_null_semantic_identities : an_unsupported_event_request
{
    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = _planner.Plan(_request with { IdentityCatalog = null, SemanticIdentities = [null!], ImplementationRequirements = default });

    [Fact] void should_keep_the_missing_envelope_refusal() => _plan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "STAGE-ESM-020" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);
    [Fact] void should_not_publish_artifacts() => (_plan.CanPublishArtifacts, _plan.Artifacts.IsEmpty).ShouldEqual((false, true));
    [Fact] void should_carry_no_inventory_without_usable_identities() => _plan.Inventory.ShouldBeNull();
}
