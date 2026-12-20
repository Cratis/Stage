// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Stage.Contracts.Rendering;

namespace Cratis.Stage.Rendering.Cratis.for_CratisFrontendApplicationScaffold.given;

internal static class CustomizationsHook
{
    const string Hook =
        """

        // Customizations/index.ts (or .tsx) is the user-owned frontend behavior hook.
        // No Stage plan writes this file.
        const customizations = await loadStageCustomizations(import.meta.glob('../Customizations/index.{ts,tsx}'));

        """;

    public static PlannedArtifact Restore(PlannedArtifact artifact) => artifact.RelativePath == ".frontend/main.tsx" && artifact.Kind == PlannedArtifactKind.Text
        ? PlannedArtifact.CreateText(artifact.RelativePath, Restore(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan())), artifact.Sources)
        : artifact;

    public static string Restore(string path, string text) => path == ".frontend/main.tsx"
        ? text.Replace("    loadStageCustomizations,\n", string.Empty, StringComparison.Ordinal)
            .Replace(Hook, string.Empty, StringComparison.Ordinal)
            .Replace(
                "<App components={{ ...cratisComponentsRuntimePackage.components, ...customizations.components }} isVisible={customizations.isVisible} />",
                "<App components={cratisComponentsRuntimePackage.components} />",
                StringComparison.Ordinal)
        : text;
}
