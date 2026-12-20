// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_admitting_rule_specifications;

public class with_an_incomplete_caller : Specification
{
    [Theory]
    [InlineData("claim \"sub\" = \"clerk-1\"")]
    [InlineData("authenticated")]
    void should_refuse_the_specification_that_reaches_a_caller_read(string callerFixture)
    {
        var scenario = validation_body_model.AcceptingSpecification().Replace(
            "        when PlaceOrder", $"        given caller\n          {callerFixture}\n        when PlaceOrder", StringComparison.Ordinal);
        var source = validation_body_model.Command("return context.CausedBy.Subject == \"clerk-1\";");
        var loaded = validation_body_model.Load(source + scenario);
        var specification = loaded.Model.Application.Modules.Single().Features.Single().Slices.Single().Specifications.Single();
        var plan = opaque_policy_model.Plan(loaded);

        plan.Refusals.ShouldContain(refusal => refusal.Artifact == specification.Id && refusal.Codes.Contains("STAGE-ESM-011"));
    }
}
#endif
