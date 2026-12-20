// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_rehearsals.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_rehearsals;

/// <summary>
/// A rehearsal has no command or query to read a value from, so a policy that compares a claim with one cannot decide who may select it.
/// </summary>
public class with_a_rehearsal_policy_that_reads_a_command : Specification
{
    ExecutableSemanticModel _model = null!;
    ArtifactRenderProfile _profile = null!;
    ArtifactRenderPlan _plan = null!;

    void Establish()
    {
        var compilation = a_model_with_rehearsals.Compile();
        var model = compilation.Model;
        var claim = new SemanticClaimCondition("reference", SemanticClaimTargetKind.Artifact, "reference");
        _model = ExecutableSemanticModel.Create(model.LanguageVersion, model.SemanticVersion, model.Application with
        {
            Policies = [.. model.Application.Policies.Select(policy => policy.Name == "RehearsalUsers" ? policy with { Condition = claim } : policy)]
        });
        _profile = a_model_with_rehearsals.Profile(compilation);
    }

    void Because() => _plan = a_model_with_rehearsals.Plan(_model, _profile);

    [Fact]
    void should_refuse_the_policy_for_the_rehearsal() => _plan.Diagnostics.Where(diagnostic => diagnostic.Code == "STAGE-ESM-092").Select(diagnostic => diagnostic.Message).ShouldContainOnly(
        "Rehearsal 'Staging' authorizes with policy 'RehearsalUsers', which compares claim 'reference' with a value of a command or query; a rehearsal has no command or query to supply it, so name a policy over the caller alone (roles, claims with literal values, authentication).",
        "Rehearsal 'Staging' authorizes its overrides with policy 'RehearsalUsers', which compares claim 'reference' with a value of a command or query; a rehearsal has no command or query to supply it, so name a policy over the caller alone (roles, claims with literal values, authentication).");
}
#endif
