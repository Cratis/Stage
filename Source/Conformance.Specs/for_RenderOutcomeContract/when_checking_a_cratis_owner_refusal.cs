// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner.given;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_RenderOutcomeContract;

public class when_checking_a_cratis_owner_refusal : an_unsupported_event_request
{
    ArtifactRenderPlan _plan = null!;
    ImmutableArray<string> _problems;

    void Establish()
    {
        Replace(_registerProject.Events.Single(), "Name", "Name");
        _plan = _planner.Plan(_request);
    }

    // This vector exercises owner errors, not any reviewed plan-wide safety dispositions.
    void Because() => _problems = RenderOutcomeContract.Problems(_plan, []);

    [Fact] void should_refuse_the_plan() => _plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Refused);

    [Fact]
    void should_report_the_non_safety_error() => _plan.Diagnostics.ShouldContain(diagnostic =>
        diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Code == "STAGE-ESM-012" && diagnostic.Artifact == _unsupportedEvent);

    [Fact] void should_accept_the_contained_errors() => _problems.ShouldBeEmpty();
}
