// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_rehearsals.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_rehearsals;

/// <summary>
/// A rehearsal has no command or query to read a value from, so a policy that compares a claim with one cannot decide who may select it.
/// The model refuses such a policy before it reaches the renderer.
/// </summary>
public class with_a_rehearsal_policy_that_reads_a_command : Specification
{
    ExecutableSemanticModel _model = null!;
    Exception _error = null!;

    void Establish() => _model = a_model_with_rehearsals.Compile().Model;

    void Because()
    {
        var claim = new SemanticClaimCondition("reference", SemanticClaimTargetKind.Artifact, "reference");
        _error = Record.Exception(() => ExecutableSemanticModel.Create(_model.LanguageVersion, _model.SemanticVersion, _model.Application with
        {
            Policies = [.. _model.Application.Policies.Select(policy => policy.Name == "RehearsalUsers" ? policy with { Condition = claim } : policy)]
        }));
    }

    [Fact]
    void should_refuse_the_policy_for_the_rehearsal() => Assert.IsType<InvalidSemanticContract>(_error);
}
#endif
