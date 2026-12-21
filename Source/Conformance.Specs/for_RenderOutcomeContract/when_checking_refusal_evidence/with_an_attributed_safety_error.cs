// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_RenderOutcomeContract.when_checking_refusal_evidence;

public class with_an_attributed_safety_error : given.outcome_vectors
{
    const string Code = "STAGE-ESM-016";
    const string Message = "The model's language/semantic version is not one the Cratis ESM planner has audited.";

    ArtifactRenderPlan _plan = null!;
    ImmutableArray<string> _problems;

    void Establish()
    {
        var error = new ArtifactRenderDiagnostic(Code, ArtifactRenderDiagnosticSeverity.Error, Message, Id(1));
        _plan = Plan([Rendered(1) with { Outcome = ArtifactRenderOutcome.Refused, RefusalReasons = [error] }]);
    }

    void Because() => _problems = RenderOutcomeContract.Problems(_plan, [new(Code, Message, RenderOutcomeSafetyCategory.Trust)]);

    [Fact] void should_reject_owner_evidence_for_a_safety_error() => _problems.ShouldContainOnly($"Safety refusal attributed to an owner: {Code}.");
}
