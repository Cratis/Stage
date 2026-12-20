// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSpecificationAdmission.when_validating_reaction_appends;

public class with_invocation_expectations_and_a_constraint_target_append : for_SemanticReactionSpecificationRenderer.given.a_constraint_target_with_invocation_expectations
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void should_decline_protected_invocations_that_the_append_scenario_cannot_execute(bool handlesRefusal)
    {
        if (handlesRefusal)
        {
            var trigger = _located.Slice.Reactions.Single().Triggers.Single();
            var invocation = trigger.Invokes.Single() with { OnRefused = [new("validation", null, [])] };
            ChangeReaction(reaction => reaction with { Triggers = [trigger with { Invokes = [invocation] }] });
        }

        ValidateExpectations();
        Validate();
        if (handlesRefusal)
        {
            Assert.Equal("STAGE-ESM-011", Assert.Single(_diagnostics).Code);
        }
        else
        {
            Assert.Empty(_diagnostics);
        }
    }
}
#endif
