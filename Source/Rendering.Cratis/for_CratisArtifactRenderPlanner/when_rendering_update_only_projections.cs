// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSurfaceLedger;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_rendering_update_only_projections
{
    [Theory]
    [InlineData(false, "from.UpdateOnly();")]
    [InlineData(true, "updateOnly: true")]
    void should_render_the_handler_as_update_only(bool modelBound, string updateOnly)
    {
        var plan = when_rendering_model_bound_projections.Plan(when_classifying_update_only_projection_handlers.Source, modelBound);

        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        var generated = when_rendering_read_model_absence.Files(plan);
        Assert.Single(generated, file => file.Content.Contains(updateOnly, StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-093");
    }
}
