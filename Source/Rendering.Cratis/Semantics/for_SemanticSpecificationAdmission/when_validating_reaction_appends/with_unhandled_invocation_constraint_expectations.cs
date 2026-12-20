// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSpecificationAdmission.when_validating_reaction_appends;

public class with_unhandled_invocation_constraint_expectations : for_SemanticReactionSpecificationRenderer.given.a_reaction_specification
{
    void Establish() => Prepare(invocation_constraint_model.Source);

    [Theory]
    [InlineData(null)]
    [InlineData("custom-code")]
    public void should_refuse_an_invocation_without_a_matchable_constraint_branch(string? selector)
    {
        var trigger = _located.Slice.Reactions.Single().Triggers.Single();
        var invocation = trigger.Invokes.Single();
        ChangeReaction(reaction => reaction with
        {
            Triggers = [trigger with { Invokes = [invocation with { OnRefused = selector is null ? [] : [new(selector, null, [])] }] }]
        });
        Validate();
        var diagnostic = Assert.Single(_diagnostics);
        Assert.Equal("STAGE-ESM-011", diagnostic.Code);
        Assert.Equal(_specification.Id, diagnostic.Artifact);
    }
}
