// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_RenderOutcomeContract.when_checking_refusal_evidence;

public class with_a_duplicate_error : given.outcome_vectors
{
    ArtifactRenderPlan _plan = null!;
    ImmutableArray<string> _problems;

    void Establish()
    {
        var error = new ArtifactRenderDiagnostic("STAGE-ESM-012", ArtifactRenderDiagnosticSeverity.Error, "Unsupported property name.", Id(1));
        var owner = Rendered(1) with { Outcome = ArtifactRenderOutcome.Refused, RefusalReasons = [error] };
        var application = _request.Model.Application;
        var scope = new ArtifactRenderConstruct(application.Id, ArtifactRenderConstructKind.Application, null, ArtifactRenderOutcome.Refused)
        {
            SemanticLocator = SemanticAddress.ForApplication(ApplicationIdentity.Create(application.Name)),
            RefusalReasons = [error]
        };
        _plan = ArtifactRenderPlan.Create(_request, [], [error]).WithInventory(ArtifactRenderInventory.Create([owner, scope]));
    }

    void Because() => _problems = RenderOutcomeContract.Problems(_plan, []);

    [Fact] void should_reject_evidence_recorded_on_multiple_owners() => _problems.ShouldContainOnly("Duplicate refusal evidence: STAGE-ESM-012 (2 occurrences).");
}
