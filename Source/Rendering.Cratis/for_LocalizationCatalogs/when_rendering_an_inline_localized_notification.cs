// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text.Json;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Naming.Imports.for_FrameworkNameCatalog.given;
using Cratis.Stage.Rendering.Cratis.Scene;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_rendering_an_inline_localized_notification : given.a_localized_model
{
    const string EnglishFile = "work-items.en.strings";
    const string NorwegianFile = "work-items.nb.strings";
    static readonly string _fixture = Path.Combine(a_restored_scaffold.RepositoryRoot().FullName, "Source", "Frontend", "Runtime", "src", "fixtures", "localized-notifications");

    void Because()
    {
        var authored = Path.Combine(_fixture, "authored");
        var catalogs = new Dictionary<string, string>
        {
            [EnglishFile] = File.ReadAllText(Path.Combine(authored, EnglishFile)),
            [NorwegianFile] = File.ReadAllText(Path.Combine(authored, NorwegianFile)),
        };
        var source = File.ReadAllText(Path.Combine(authored, "WorkItems.play"));
        _plan = Plan(catalogs, source: source, playPath: "WorkItems.play");
        Assert.True(_plan.Success, string.Join("; ", _plan.Diagnostics.Select(diagnostic => diagnostic.Message)));
    }

    [Fact]
    void should_carry_the_key_and_the_named_row_binding_in_the_notification()
    {
        var scene = JsonElement.Parse(Frontend(_plan, StageSceneDocument.RelativePath));
        var screen = Assert.Single(scene.GetProperty("screens").EnumerateArray());
        var components = screen.GetProperty("slotContent").GetProperty("content").EnumerateArray();
        var table = Assert.Single(components, component => component.GetProperty("componentName").GetString() == "core:table");
        var behavior = Assert.Single(table.GetProperty("behaviors").EnumerateArray());
        var binding = Assert.Single(behavior.GetProperty("bindings").EnumerateArray());
        var notification = Assert.Single(binding.GetProperty("otherwise").EnumerateArray());
        Assert.Equal("Notify", notification.GetProperty("kind").GetString());
        Assert.Equal("workItem.closed", notification.GetProperty("message").GetProperty("stringsKey").GetString());
        var argument = Assert.Single(notification.GetProperty("arguments").EnumerateArray());
        Assert.Equal("title", argument.GetProperty("name").GetString());
        Assert.Equal("item.title", argument.GetProperty("value").GetProperty("path").GetString());
    }

    [Theory]
    [InlineData("Shell/messages.en.json", "{title} is closed")]
    [InlineData("locales/nb/workItem.json", "{title} er lukket")]
    void should_emit_the_catalog_template_under_the_arc_message_id(string path, string template)
    {
        var catalog = JsonElement.Parse(Frontend(_plan, path));
        Assert.Equal(template, catalog.GetProperty("app.workItem.closed").GetString());
    }

    [Theory]
    [InlineData(StageSceneDocument.RelativePath)]
    [InlineData("Shell/messages.en.json")]
    [InlineData("locales/nb/workItem.json")]
    [InlineData("localization.json")]
    void should_emit_the_artifact_used_in_the_runtime_spec(string path)
    {
        var rendered = SceneJsonIndentation.Restore(Assert.Single(_plan.Artifacts, artifact => artifact.RelativePath == path));
        var fixture = File.ReadAllBytes(Path.Combine(_fixture, "rendered", path));
        Assert.Equal(SHA256.HashData(rendered.Bytes.AsSpan()), SHA256.HashData(fixture));
    }
}
