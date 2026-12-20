// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;
using Cratis.Stage.Contracts.Rendering;

namespace Cratis.Stage.Rendering.Cratis.for_CratisBackendApplicationScaffold.given;

/// <summary>
/// Restores the application project from before Cratis/Stage#1242 kept the localization catalogs out of the web content.
/// </summary>
internal static class LocalizationCatalogContent
{
    const string Exclusion =
        "    <!-- The localization catalogs are compiled into the frontend; the Web SDK would otherwise copy every JSON file to the output. -->\n" +
        "    <StageLocalizationCatalog Include=\"**/messages.en.json;locales/**;localization.json\"\n" +
        "                              Exclude=\"wwwroot/**;bin/**;obj/**;node_modules/**;**/.*/**\" />\n" +
        "    <Content Remove=\"@(StageLocalizationCatalog)\" />\n" +
        "    <None Remove=\"@(StageLocalizationCatalog)\" />\n";

    internal static ImmutableArray<ArtifactRenderInput> Restore(ImmutableArray<ArtifactRenderInput> inputs, string project) =>
        [.. inputs.Select(input => input.Name == $"cratis-scaffold:text:{project}.csproj"
            ? CratisArtifactRenderInput.CreateText($"{project}.csproj", input.Version, RestoreProject(Encoding.UTF8.GetString(input.Bytes.AsSpan())))
            : input)];

    internal static PlannedArtifact Restore(PlannedArtifact artifact, string project) => artifact.RelativePath == $"{project}.csproj"
        ? PlannedArtifact.CreateText(artifact.RelativePath, RestoreProject(Encoding.UTF8.GetString(artifact.Bytes.AsSpan())), artifact.Sources)
        : artifact;

    static string RestoreProject(string text)
    {
        if (text.Split(Exclusion, StringSplitOptions.None).Length != 2)
        {
            throw new InvalidOperationException("The frozen application project no longer contains the exact localization catalog exclusion.");
        }

        return text.Replace(Exclusion, string.Empty, StringComparison.Ordinal);
    }
}
