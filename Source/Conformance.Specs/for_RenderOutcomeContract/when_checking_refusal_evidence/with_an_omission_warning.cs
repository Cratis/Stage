// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_RenderOutcomeContract.when_checking_refusal_evidence;

public class with_an_omission_warning : given.outcome_vectors
{
    const string Code = "VECTOR-OMISSION";

    ArtifactRenderPlan _plan = null!;
    ImmutableArray<string> _problems;

    void Establish()
    {
        var owner = new ArtifactRenderConstruct(Id(1), ArtifactRenderConstructKind.Specification, "model/outcomes.play", ArtifactRenderOutcome.Refused)
        {
            SemanticLocator = Locator(1),
            RefusalReasons = [new(Code, ArtifactRenderDiagnosticSeverity.Warning, "Specification is not rendered.", Id(1))]
        };
        _plan = Omitting([owner], [new(owner.Identity, "specification", [Code])]);
    }

    void Because() => _problems = RenderOutcomeContract.Problems(_plan, []);

    [Fact] void should_reject_a_warning_as_error_evidence() => _problems.ShouldContainOnly($"Refusal evidence is not an emitted error: {Code}.");
}
