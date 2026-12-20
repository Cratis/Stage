// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_RenderOutcomeContract.when_checking_omission_reports;

public class with_an_unreported_cascade : given.outcome_vectors
{
    ArtifactRenderPlan _plan = null!;
    ImmutableArray<string> _problems;

    void Establish() => _plan = Omitting(
        [Degraded(1, ArtifactRenderDegradationCodes.UnsupportedConstruct), Rendered(2)],
        [new(Id(2), "type", [ArtifactRenderDegradationCodes.DependencyDegradation])]);

    void Because() => _problems = RenderOutcomeContract.Problems(_plan, []);

    [Fact] void should_report_only_the_unreported_dependant() => _problems.ShouldContainOnly($"Unreported omission: {Id(2)}: STAGE-DEGRADE-005.");
}
