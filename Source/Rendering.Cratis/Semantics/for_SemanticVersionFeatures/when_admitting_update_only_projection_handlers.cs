// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSurfaceLedger;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticVersionFeatures;

public class when_admitting_update_only_projection_handlers
{
    [Theory]
    [InlineData("child")]
    [InlineData("nested")]
    [InlineData("parent key")]
    [InlineData("join")]
    [InlineData("join removal")]
    void should_refuse_update_only_outside_the_supported_root_shape(string shape)
    {
        var model = invoice_model.Compile(when_classifying_update_only_projection_handlers.Source);
        var slice = SemanticVersionFeatures.Slices(model.Application).Single(slice => slice.Projections.Length > 0);
        var projection = Assert.Single(slice.Projections);
        var root = projection.Scope!;
        var handler = Assert.Single(root.From, from => from.UpdateOnly);
        var identifier = Assert.Single(slice.ReadModels).Properties.Single(property => property.IsIdentifier).Id;
        var update = SemanticProjectionScope.Empty with { From = [handler] };
        var withoutUpdate = root.From.Remove(handler);
        var invalid = shape switch
        {
            "child" => root with { From = withoutUpdate, Children = [new(identifier, identifier, update)] },
            "nested" => root with { From = withoutUpdate, Nested = [new(identifier, update)] },
            "parent key" => root with { From = [.. withoutUpdate, handler with { ParentKey = handler.Key }] },
            "join" => root with { Joins = [new(handler.EventContract, identifier, [])] },
            _ => root with { Nested = [new(identifier, SemanticProjectionScope.Empty with { JoinRemovals = [new(handler.EventContract, handler.Key)] })] }
        };

        var refusal = Assert.Single(SemanticVersionFeatures.UpdateOnlyProjectionsInSlice(slice with { Projections = [projection with { Scope = invalid }] }));

        Assert.Equal("STAGE-ESM-093", refusal.Code);
        Assert.Equal(projection.Id, refusal.Artifact);
    }
}
