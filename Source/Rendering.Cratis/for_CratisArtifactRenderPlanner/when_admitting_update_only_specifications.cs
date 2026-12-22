// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSurfaceLedger;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_admitting_update_only_specifications
{
    [Fact]
    void should_render_around_only_the_specifications_exercising_update_only()
    {
        const string source = when_classifying_update_only_projection_handlers.Source + "\n" + """
                  specification UpdateWithoutCreation
                    when append ProjectRenamed
                      for "transport"
                      projectId = "missing"
                      label = "ignored"
                    then no readmodel ProjectStatus for "missing"
                  specification ReadAfterUpdate
                    given ProjectCreated
                      for "created"
                      projectId = "created"
                      label = "original"
                    given ProjectRenamed
                      for "created"
                      projectId = "created"
                      label = "updated"
                    then query GetProjectStatus
                      arguments
                        projectId = "created"
                      result
                        projectId = "created"
                        label = "updated"
                  specification CreatedProjectsAreVisible
                    given ProjectCreated
                      for "created"
                      projectId = "created"
                      label = "original"
                    then readmodel ProjectStatus
                      projectId = "created"
                      label = "original"
            """;
        var profile = CratisRendering.CreateProfile("Projects", new("Projects", "Projects"));
        var renderAround = ArtifactRenderProfile.Create(
            profile.Target,
            profile.TargetVersion,
            profile.Renderer,
            profile.RendererVersion,
            [.. profile.Inputs.Where(input => input.Name != RefusalModeInput.Name), RefusalModeInput.Create(ArtifactRefusalMode.RenderAround)]);

        var plan = when_rendering_model_bound_projections.Plan(source, renderAround);

        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        Assert.Equal(2, plan.Diagnostics.Count(diagnostic => diagnostic.Code == "STAGE-ESM-011" && diagnostic.Message.Contains("Cratis/Chronicle#7004", StringComparison.Ordinal)));
        Assert.Equal(2, plan.Refusals.Length);
        var files = when_rendering_read_model_absence.Files(plan);
        Assert.Contains(files, file => file.Content.Contains("from.UpdateOnly();", StringComparison.Ordinal));
        Assert.Contains(files, file => file.Content.Contains("class when_created_projects_are_visible_is_projected", StringComparison.Ordinal));
        Assert.DoesNotContain(files, file => file.Content.Contains("class when_update_without_creation", StringComparison.Ordinal) ||
            file.Content.Contains("class when_read_after_update", StringComparison.Ordinal));
    }
}
