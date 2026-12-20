// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip;

public class when_rejecting_anonymous_policies_collisions
{
    [Theory]
    [InlineData("AnonymousPoliciesCorpus.V31", "collision")]
    [InlineData("AnonymousPoliciesCorpus.V31", "case-collision")]
    [InlineData("EsmGoldenVectors.V31", "collision")]
    [InlineData("EsmGoldenVectors.V31", "case-collision")]
    public void should_refuse_ambiguous_registrations_instead_of_emitting_an_open_operation(string fixture, string control)
    {
        var generated = anonymous_policy_fixtures.GenerateControl(anonymous_policy_fixtures.Get(fixture), control);
        Assert.Contains(generated.Diagnostics, diagnostic => diagnostic.Code == "SP0086");
        Assert.True(string.IsNullOrWhiteSpace(generated.Source), "An ambiguous anonymous registration must not emit executable source.");
    }

    [Theory]
    [InlineData("AnonymousPoliciesCorpus.V31")]
    [InlineData("EsmGoldenVectors.V31")]
    public void should_refuse_anyone_and_a_protected_requirement_instead_of_dropping_the_conjunct(string fixture)
    {
        var generated = anonymous_policy_fixtures.GenerateControl(anonymous_policy_fixtures.Get(fixture), "protected");
        Assert.Contains(generated.Diagnostics, diagnostic => diagnostic.Code == "SP0085");
        Assert.True(string.IsNullOrWhiteSpace(generated.Source), "An unrepresentable anonymous conjunction must not emit executable source.");
    }

    [Theory]
    [InlineData("AnonymousPoliciesCorpus.V31")]
    [InlineData("EsmGoldenVectors.V31")]
    public void should_not_infer_anonymous_access_from_an_unregistered_policy_name(string name)
    {
        var fixture = anonymous_policy_fixtures.Get(name);
        var generated = anonymous_policy_fixtures.GenerateControl(fixture, "missing");
        var recovered = anonymous_policy_fixtures.Recompile(fixture.Model.Application.Name, generated.Source);
        var command = anonymous_policy_fixtures.Slice(recovered).Commands.Single();
        Assert.NotNull(command.Authorization);
        Assert.DoesNotContain(recovered.Application.Policies, policy => policy.Condition is SemanticAnonymousCondition);
    }
}
#endif
