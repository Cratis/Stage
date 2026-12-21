// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticReactorArtifactRenderer.when_rendering_authenticated_reaction_bodies;

public class with_camel_case_event_aliases : given.a_rendered_reaction_body
{
    const string AliasedBody = "return title.Length > 0 && context is not null ? new object[] { new TicketOpened(title) } : null;";
    const string OwnLocalBody = "var title = \"x\"; return context is not null ? new object[] { new TicketOpened(title) } : null;";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_publish_and_compile(bool file)
    {
        RenderBody(AliasedBody, file);
        ShouldPublishAndCompile(AliasedBody);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_alias_the_camel_case_name(bool file)
    {
        RenderBody(AliasedBody, file);
        Assert.Contains("var title = @event.Title;", Handler, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_not_bind_the_unused_pascal_case_name(bool file)
    {
        RenderBody(AliasedBody, file);
        Assert.DoesNotContain("var Title =", Handler, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_keep_the_bodys_own_local_and_compile(bool file)
    {
        RenderBody(OwnLocalBody, file);
        ShouldPublishAndCompile(OwnLocalBody);
        Assert.DoesNotContain("= @event.Title;", Handler, StringComparison.Ordinal);
    }

    void RenderBody(string body, bool file) => Plan = opaque_policy_model.Plan(reaction_body_model.Load(body, file));
}
#endif
