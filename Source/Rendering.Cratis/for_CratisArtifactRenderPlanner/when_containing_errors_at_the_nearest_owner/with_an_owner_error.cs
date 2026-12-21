// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_containing_errors_at_the_nearest_owner;

public class with_an_owner_error : an_unsupported_event_request
{
    ArtifactRenderPlan _plan = null!;

    void Establish() => Replace(_registerProject.Events.Single(), "Name", "Name");

    void Because() => _plan = _planner.Plan(_request);

    [Fact] void should_refuse_the_plan() => _plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Refused);

    [Fact]
    void should_record_the_original_errors_on_the_event()
    {
        var owner = _plan.Inventory!.Constructs.Single(construct => construct.Identity == _unsupportedEvent);
        (owner.Kind, owner.Outcome).ShouldEqual((ArtifactRenderConstructKind.Event, ArtifactRenderOutcome.Refused));
        var reasons = _plan.Diagnostics.Where(diagnostic => diagnostic.Code == "STAGE-ESM-012" && diagnostic.Artifact == _unsupportedEvent).ToArray();
        reasons.Length.ShouldEqual(2);
        owner.RefusalReasons.ToHashSet().SetEquals(reasons).ShouldBeTrue();
    }

    [Fact]
    void should_contain_each_non_safety_error_exactly_once()
    {
        var errors = _plan.Diagnostics.Where(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);
        var evidence = _plan.Inventory!.Constructs.SelectMany(construct => construct.RefusalReasons).ToLookup(reason => reason);
        errors.All(error => evidence[error].Count() == 1).ShouldBeTrue();
    }
}
