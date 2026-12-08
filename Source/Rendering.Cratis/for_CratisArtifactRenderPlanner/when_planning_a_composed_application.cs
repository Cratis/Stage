// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.RegularExpressions;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Scene;
using Xunit;

#pragma warning disable MA0110, SA1202 // The current SDK does not generate implementations for these regex members in this project.
namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_planning_a_composed_application : a_composed_register_project_application
{
    void Because() => _plan = _planner.Plan(_request);

    [Fact] void should_plan_without_errors() => _plan.Diagnostics.ShouldBeEmpty();

    [Fact] void should_carry_the_composed_scene() => Artifact(SceneCompositionInput.RelativePath).ShouldNotBeNull();

    [Fact] void should_bind_the_composed_scene_to_the_generated_proxies() => Artifact(SceneBindingsRenderer.RelativePath).ShouldNotBeNull();

    [Fact]
    void should_register_the_command_under_its_semantic_name() =>
        Text(Artifact(SceneBindingsRenderer.RelativePath)).ShouldContain("registerCommands({\"RegisterProject\": __sceneCommand0});");

    /// <summary>
    /// A proxy is imported from the slice folder that declares it, because that is where the generator writes it.
    /// </summary>
    [Fact]
    void should_import_each_proxy_from_the_slice_that_declares_it() =>
        Text(Artifact(SceneBindingsRenderer.RelativePath)).ShouldContain("from '../Projects/Registration/RegisterProject'");

    [Fact]
    void should_import_a_query_proxy_from_its_own_slice() =>
        Text(Artifact(SceneBindingsRenderer.RelativePath)).ShouldContain("from '../Projects/Registration/ProjectLookup'");

    [Fact]
    void should_register_the_keyed_query_under_its_semantic_name() =>
        Text(Artifact(SceneBindingsRenderer.RelativePath)).ShouldContain($"registerQueryIdentity(\"ProjectById\", \"{_projectLookup.Queries.Single().Id}\", __sceneQuery0);");

    [Fact]
    void should_write_the_authored_scene_as_indented_json_without_changing_its_content()
    {
        var json = Text(Artifact(SceneCompositionInput.RelativePath));
        json.ShouldContain("\n  \"");
        json.ShouldNotContain("\r");
        JsonElement.DeepEquals(JsonElement.Parse(json), JsonElement.Parse(CanonicalSceneJson.Serialize(_scene))).ShouldBeTrue();
    }

    [Fact]
    void should_not_duplicate_identity_bindings_in_the_legacy_registry() =>
        Text(Artifact(SceneBindingsRenderer.RelativePath)).ShouldNotContain("registerQueries");

    /// <summary>
    /// A query or command route is a runtime fact owned by Arc. A generated application that embedded one would
    /// drift from the endpoints Arc actually registers, silently, the first time either convention changed.
    /// </summary>
    /// <remarks>
    /// The dev-server proxy in <c language="json">.frontend/vite.config.ts</c> is deliberately excluded: its paths forward the
    /// browser to the backend origin during development and are not how anything binds to a command or query.
    /// </remarks>
    [Fact]
    void should_never_embed_an_http_route_in_emitted_application_typescript() =>
        _plan.Artifacts
            .Any(_ => (_.RelativePath.EndsWith(".ts", StringComparison.Ordinal) || _.RelativePath.EndsWith(".tsx", StringComparison.Ordinal)) &&
                !_.RelativePath.StartsWith(".frontend/", StringComparison.Ordinal) &&
                QuotedRootPath().IsMatch(Text(_)))
            .ShouldBeFalse();

    static readonly Regex _quotedRootPath = new("['\"]/[a-z]", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(1000));

    static Regex QuotedRootPath() => _quotedRootPath;
}
