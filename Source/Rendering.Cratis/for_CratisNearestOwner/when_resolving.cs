// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisNearestOwner;

public class when_resolving : for_CratisSemanticInventory.given.an_inventory_request
{
    [Theory]
    [InlineData("owner", ArtifactRenderConstructKind.Command)]
    [InlineData("slice", ArtifactRenderConstructKind.Feature)]
    [InlineData("feature", ArtifactRenderConstructKind.Feature)]
    [InlineData("module", ArtifactRenderConstructKind.Module)]
    [InlineData("application", ArtifactRenderConstructKind.Application)]
    [InlineData("unselected", ArtifactRenderConstructKind.Application)]
    [InlineData("unknown", ArtifactRenderConstructKind.Application)]
    void should_choose_the_nearest_selected_owner(string artifact, ArtifactRenderConstructKind kind)
    {
        var application = _request.Model.Application;
        var module = application.Modules.Single();
        var feature = module.Features.Single();
        var command = _registration.Commands.Single().Id;
        var unknown = default(SemanticId);
        var cases = new Dictionary<string, (SemanticId Artifact, SemanticId Owner)>
        {
            ["owner"] = (command, command),
            ["slice"] = (_registration.Id, feature.Id),
            ["feature"] = (feature.Id, feature.Id),
            ["module"] = (module.Id, module.Id),
            ["application"] = (application.Id, application.Id),
            ["unselected"] = (_renaming.Commands.Single().Id, application.Id),
            ["unknown"] = (unknown, application.Id)
        };
        var (id, expected) = cases[artifact];
        var scoped = _request with { Scope = new(ArtifactRenderScopeKind.Slice, _registration.Id) };

        CratisNearestOwner.Resolve(new(scoped, _options), id).ShouldEqual((expected, kind));
    }
}
