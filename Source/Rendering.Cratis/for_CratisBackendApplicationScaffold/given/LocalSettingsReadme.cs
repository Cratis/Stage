// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;
using Cratis.Stage.Contracts.Rendering;

namespace Cratis.Stage.Rendering.Cratis.for_CratisBackendApplicationScaffold.given;

internal static class LocalSettingsReadme
{
    const string RunSuffix = " -e ASPNETCORE_ENVIRONMENT=Development\n";
    const string Customize =
        """
        Use `Customizations/index.ts` (or `.tsx`) for frontend behavior.

        Put local development overrides, such as a different Chronicle endpoint or event
        store or MongoDB server, in `appsettings.Development.json`. The run command above
        sets `Development`, so this file loads after `appsettings.json`. No Stage plan
        writes it. Keep secrets in user secrets or environment variables.

        """;

    internal static ImmutableArray<ArtifactRenderInput> Restore(ImmutableArray<ArtifactRenderInput> inputs) =>
        [.. inputs.Select(input => input.Name == "cratis-scaffold:text:README.md"
            ? CratisArtifactRenderInput.CreateText("README.md", input.Version, RestoreText(Encoding.UTF8.GetString(input.Bytes.AsSpan())))
            : input)];

    internal static PlannedArtifact Restore(PlannedArtifact artifact) => artifact.RelativePath == "README.md" && artifact.Kind == PlannedArtifactKind.Text
        ? PlannedArtifact.CreateText(artifact.RelativePath, RestoreText(Encoding.UTF8.GetString(artifact.Bytes.AsSpan())), artifact.Sources)
        : artifact;

    static string RestoreText(string text) => text.Replace(RunSuffix, "\n", StringComparison.Ordinal)
        .Replace(Customize, string.Empty, StringComparison.Ordinal);
}
