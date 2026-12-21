// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_validation_bodies;

public class with_an_anonymous_caller_comparison : Specification
{
    const string Body = "return context.CausedBy == global::Invoices.TypedContexts.CausedBy.NotSet;";

    RenderedFile[] _files = [];

    void Because()
    {
        var plan = opaque_policy_model.Plan(validation_body_model.Load(validation_body_model.Command(Body)));
        _files = [.. opaque_policy_model.Files(plan)];
    }

    [Fact]
    void should_preserve_the_comparison_with_the_anonymous_sentinel() =>
        _files.ShouldContain(file => file.Content.Contains(Body, StringComparison.Ordinal));

    [Fact]
    void should_supply_the_same_sentinel_for_an_anonymous_arc_identity() =>
        _files.ShouldContain(file => file.Content.Contains("identity.IsAnonymous ? global::Invoices.TypedContexts.CausedBy.NotSet :", StringComparison.Ordinal));
}
#endif
