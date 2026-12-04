// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Scaffolding;

/// <summary>
/// Shows the text Cratis Components draws itself - dialog buttons, date pickers, table chrome - in the language the
/// application is shown in, when the model has strings in more than one language.
/// </summary>
/// <remarks>
/// <para>
/// The frontend then mounts the Components provider that follows the Arc locale, inside the Arc root, and installs the
/// language packs Arc and Components publish for the application's languages. Arc's localization plugin finds an
/// installed pack by its name and generates its loader, so a pack only has to be a dependency.
/// </para>
/// <para>
/// A language without a published pack shows that platform text in English, and an application with one language keeps
/// the scaffold exactly as it is.
/// </para>
/// </remarks>
internal static class LocalizedComponentsScaffold
{
    const string MainModule = ".frontend/main.tsx";
    const string PackageJson = "package.json";
    const string ProviderImport = "import { CratisComponentsProvider } from '@cratis/components';\n";
    const string RuntimeImport = "    App,\n    StageSourceProvider,\n";
    const string ArcPackage = "    \"@cratis/arc\": ";
    const string ComponentsPackage = "    \"@cratis/components\": ";

    // The languages @cratis/arc.locale.<tag> and @cratis/components.locale.<tag> are both published for, at the
    // version of the product they translate. English is built into both products.
    static readonly FrozenSet<string> _publishedPacks = new[] { "nb" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Patches the frontend entry point and its package manifest for an application with more than one language; any
    /// other artifact, and every artifact of an application with at most one language, passes through unchanged.
    /// </summary>
    /// <param name="artifact">The scaffold artifact.</param>
    /// <param name="strings">The application's strings, if it has any.</param>
    /// <returns>The patched artifact, or the artifact itself.</returns>
    internal static PlannedArtifact Patch(PlannedArtifact artifact, StringsCatalogInput.Catalog? strings)
    {
        if (strings is not { Locales.Count: > 1 }) return artifact;
        return artifact.RelativePath switch
        {
            MainModule => Rewrite(artifact, Provider),
            PackageJson => Rewrite(artifact, text => Packs(text, Packs(strings.Locales.Keys))),
            _ => artifact
        };
    }

    /// <summary>
    /// Gets the published language packs that cover the given languages.
    /// </summary>
    /// <param name="languages">The language tags of the application.</param>
    /// <returns>The pack tags in ordinal order, each once.</returns>
    /// <remarks>
    /// Arc looks for a pack under the language tag and then under each shorter tag, in lower case, so
    /// <c language="text">nb-NO</c> is covered by the <c language="text">nb</c> pack.
    /// </remarks>
    internal static string[] Packs(IEnumerable<string> languages) =>
        [.. languages.SelectMany(Chain).Where(_publishedPacks.Contains).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    static IEnumerable<string> Chain(string language)
    {
        var tag = LocalizationCatalogs.LanguageIdentity(language).ToLowerInvariant();
        for (var end = tag.Length; end > 0; end = tag.LastIndexOf('-', end - 1))
        {
            yield return tag[..end];
        }
    }

    // The provider follows the nearest Arc locale, so it moves from around the Arc root to inside it.
    static string Provider(string text)
    {
        text = Replace(text, ProviderImport, string.Empty);
        text = Replace(text, RuntimeImport, "    App,\n    StageLocalizedComponents,\n    StageSourceProvider,\n");
        text = Replace(text, "<CratisComponentsProvider>", "<Arc locale={locale}>", "<Arc locale={locale}>");
        text = Replace(text, "</CratisComponentsProvider>", "</Arc>", "</Arc>");
        text = ReplaceInner(text, "<Arc locale={locale}>", "<StageLocalizedComponents>");
        return ReplaceInner(text, "</Arc>", "</StageLocalizedComponents>", first: true);
    }

    // A pack is published at the version of the product it translates, which is the version the manifest already pins.
    static string Packs(string text, string[] packs) =>
        packs.Length == 0 ? text : InsertPacks(InsertPacks(text, ArcPackage, "arc", packs), ComponentsPackage, "components", packs);

    static string InsertPacks(string text, string marker, string product, string[] packs)
    {
        var start = Only(text, marker);
        var end = text.IndexOf('\n', start);
        var version = text[(start + marker.Length)..end].TrimEnd(',');
        return text.Insert(end + 1, string.Concat(packs.Select(pack => $"    \"@cratis/{product}.locale.{pack}\": {version},\n")));
    }

    static PlannedArtifact Rewrite(PlannedArtifact artifact, Func<string, string> patch) =>
        PlannedArtifact.CreateText(artifact.RelativePath, patch(Encoding.UTF8.GetString(artifact.Bytes.AsSpan())), artifact.Sources);

    // Replaces the outer element's tag with the inner one's; the inner tag is then present twice until ReplaceInner runs.
    static string Replace(string text, string marker, string replacement, string? inner = null)
    {
        var index = Only(text, marker);
        if (inner is not null) Only(text, inner);
        return string.Concat(text.AsSpan(0, index), replacement, text.AsSpan(index + marker.Length));
    }

    // An opening tag nests after the one it moved inside, and a closing tag before it.
    static string ReplaceInner(string text, string marker, string replacement, bool first = false)
    {
        var index = first ? text.IndexOf(marker, StringComparison.Ordinal) : text.LastIndexOf(marker, StringComparison.Ordinal);
        return string.Concat(text.AsSpan(0, index), replacement, text.AsSpan(index + marker.Length));
    }

    static int Only(string text, string marker)
    {
        var index = text.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0 || text.IndexOf(marker, index + marker.Length, StringComparison.Ordinal) >= 0)
        {
            throw UnsupportedSemanticRendering.For(nameof(LocalizedComponentsScaffold), $"scaffold marker '{marker.Trim()}'");
        }

        return index;
    }
}
