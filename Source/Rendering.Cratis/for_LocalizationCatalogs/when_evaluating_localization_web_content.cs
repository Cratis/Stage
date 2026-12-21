// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text.Json;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_evaluating_localization_web_content : a_generated_application
{
    static readonly string[] _catalogs = ["Slice/messages.en.json", "Shell/messages.en.json", "locales/fr/project.json", "localization.json"];
    static readonly string[] _webFiles = ["wwwroot/messages.fr.json", "wwwroot/messages.en.json", "messages.fr.json"];
    string[] _content = [];
    string[] _none = [];

    async Task Because()
    {
        foreach (var path in _catalogs.Concat(_webFiles)) WriteGeneratedSupport(path, "{}");
        var evaluated = await Run("localization-project-items.log", "msbuild", "BackendHost.csproj", "-getItem:Content,None", "-nologo");
        using var project = JsonDocument.Parse(evaluated);
        _content = Items(project, "Content");
        _none = Items(project, "None");
    }

    [Fact]
    void should_keep_frontend_catalogs_out_of_backend_content() =>
        _catalogs.Intersect(_content.Concat(_none), StringComparer.Ordinal).ShouldBeEmpty();

    [Fact] void should_keep_unrelated_web_content() => _webFiles.Except(_content, StringComparer.Ordinal).ShouldBeEmpty();

    static string[] Items(JsonDocument project, string itemType) =>
        [.. project.RootElement.GetProperty("Items").GetProperty(itemType).EnumerateArray()
            .Select(item => item.GetProperty("Identity").GetString()!.Replace('\\', '/'))];
}
#endif
