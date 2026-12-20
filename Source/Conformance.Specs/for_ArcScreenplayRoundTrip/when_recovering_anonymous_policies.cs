// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;
using Cratis.Stage.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip;

public class when_recovering_anonymous_policies
{
    [Theory]
    [InlineData("AnonymousPoliciesCorpus.V31")]
    [InlineData("EsmGoldenVectors.V31")]
    public void should_recover_the_exact_anyone_condition_and_register_interest_reference_without_authentication(string name)
    {
        var fixture = anonymous_policy_fixtures.Get(name);
        string source = null!;
        arc_round_trip.Run(fixture, recovered => source = recovered);
        var model = anonymous_policy_fixtures.Recompile(fixture.Model.Application.Name, source);

        // /application/policies: no implicit authentication surrogate and no discarded named declaration.
        var policy = Assert.Single(model.Application.Policies);
        Assert.Equal("Anyone", policy.Name);
        Assert.IsType<SemanticAnonymousCondition>(policy.Condition);

        // /application/modules[Catalog]/features[Browsing]/slices[RegisterInterest]/commands[RegisterInterest]/authorization
        var module = model.Application.Modules.Single(module => module.Name == "Catalog");
        var feature = module.Features.Single(feature => feature.Name == "Browsing");
        var slice = feature.Slices.Single(slice => slice.Name == "RegisterInterest");
        var command = slice.Commands.Single(command => command.Name == "RegisterInterest");
        Assert.Equal(policy.Name, Assert.IsType<SemanticPolicyReference>(command.Authorization).Name);
    }

    [Theory]
    [InlineData("AnonymousPoliciesCorpus.V31")]
    [InlineData("EsmGoldenVectors.V31")]
    public async Task should_keep_every_exact_authored_specification_executable(string name)
    {
        var fixture = anonymous_policy_fixtures.Get(name);
        var plan = SemanticExecutionPlan.Compile(fixture.Model, []).Plan!;
        Assert.NotEmpty(plan.Specifications);
        var report = await new SemanticSpecificationExecutor().Run(plan, new([.. plan.Specifications.Keys]), new());
        Assert.Equal(plan.Specifications.Count, report.Results.Count);
        Assert.All(report.Results, result => Assert.Equal(SemanticSpecificationOutcome.Passed, result.Outcome));
    }
}
#endif
