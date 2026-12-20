// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Stage.Contracts.Rendering;

namespace Cratis.Stage.Rendering.Cratis.for_CratisFrontendApplicationScaffold.given;

// Cratis/Stage#1242 hands the application's strings to Arc: the entry point mounts an Arc locale, Vite generates the
// catalog loaders, the type check reads the catalogs and the Stage module no longer carries a strings literal. Reverse
// exactly those edits before comparing a plan with a digest frozen before them.
internal static class ArcLocalizedFrontend
{
    const string Locale =
        """

        // The application's strings are the catalogs beside its slices. Arc's localization plugin generates their
        // loaders (see vite.config.ts), and the Arc root holds the language they are shown in. An application
        // without strings has no language policy and renders without a locale.
        const policies = import.meta.glob<StageLocalizationPolicy>('../localization.json', { eager: true, import: 'default' });
        const loaders = import.meta.glob<StageCatalogLoaders>('../generated/localization-loaders.ts', { eager: true });
        const locale = createStageLocale(policies['../localization.json'], loaders['../generated/localization-loaders.ts']);
        await locale?.ready;

        """;

    const string Localized =
        """
        // The catalogs sit beside the rendered slices at the project root, one level above the Vite root. Arc's
        // localization plugin generates their loaders there; it requires the language policy, which an application
        // without strings does not have.
        const localized = existsSync(fileURLToPath(new URL('../localization.json', import.meta.url)));


        """;

    public static PlannedArtifact Restore(PlannedArtifact artifact) => artifact.Kind == PlannedArtifactKind.Text
        ? PlannedArtifact.CreateText(artifact.RelativePath, Restore(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan())), artifact.Sources)
        : artifact;

    public static string Restore(string path, string text) => RestoreLocalization(path, CustomizationsHook.Restore(path, text));

    static string RestoreLocalization(string path, string text) => path switch
    {
        ".frontend/main.tsx" => text
            .Replace("    createStageLocale,\n", string.Empty, StringComparison.Ordinal)
            .Replace("    type StageCatalogLoaders,\n    type StageLocalizationPolicy,\n", string.Empty, StringComparison.Ordinal)
            .Replace(
                "// with and the routes its generated proxies registered, and `@cratis/stage.runtime` is the same runtime a\n// live Stage renders that Scene with.",
                "// with, the routes its generated proxies registered and its strings, and `@cratis/stage.runtime` is the same\n// runtime a live Stage renders that Scene with.",
                StringComparison.Ordinal)
            .Replace("    routes: { commands: {}, queries: {} },\n};", "    routes: { commands: {}, queries: {} },\n    strings: {},\n};", StringComparison.Ordinal)
            .Replace(Locale, string.Empty, StringComparison.Ordinal)
            .Replace("<Arc locale={locale}>", "<Arc>", StringComparison.Ordinal),
        ".frontend/vite.config.ts" => text
            .Replace("import { existsSync } from 'node:fs';\n", string.Empty, StringComparison.Ordinal)
            .Replace("import { EmitMetadataPlugin, localization } from '@cratis/arc.vite';", "import { EmitMetadataPlugin } from '@cratis/arc.vite';", StringComparison.Ordinal)
            .Replace(Localized, string.Empty, StringComparison.Ordinal)
            .Replace("        ...(localized ? [localization({ root: '..' }) as PluginOption] : []),\n", string.Empty, StringComparison.Ordinal),
        ".frontend/tsconfig.json" => text.Replace("        \"resolveJsonModule\": true,\n", string.Empty, StringComparison.Ordinal),
        "src/stage.ts" => text
            .Replace("// /stage/scene and /stage/routes endpoints. Generated; do not edit.", "// /stage/scene, /stage/routes and /stage/strings endpoints. Generated; do not edit.", StringComparison.Ordinal)
            .Replace("    },\n};\n", "    },\n    strings: {},\n};\n", StringComparison.Ordinal),
        _ => text
    };
}
