// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_RenderOutcomeContract.when_checking_omission_reports;

public class with_a_reported_cascade : given.outcome_vectors
{
    ArtifactRenderPlan _plan = null!;
    ImmutableArray<string> _problems;

    void Establish()
    {
        const string root = ArtifactRenderDegradationCodes.UnknownOwnerMember;
        const string dependant = ArtifactRenderDegradationCodes.DependencyDegradation;
        _plan = Omitting(
            [
                Degraded(1, root, placeholder: ArtifactRenderPlaceholderKind.GraphProvenOmittedLeaf),
                Degraded(2, dependant, [new(Id(1), root)], ArtifactRenderPlaceholderKind.GraphProvenOmittedLeaf),
                Rendered(3)
            ],
            [new(Id(1), "type", [root]), new(Id(2), "type", [dependant])]);
    }

    void Because() => _problems = RenderOutcomeContract.Problems(_plan, []);

    [Fact] void should_accept_the_plan() => _problems.ShouldBeEmpty();
}
