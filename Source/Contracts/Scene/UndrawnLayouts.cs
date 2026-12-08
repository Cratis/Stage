// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using ScenePackage = Cratis.Scene.Model.Packages.ScenePackage;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// Finds the layouts an application declares and shows its screens in that the Stage frontend's own fallback cannot draw in full.
/// </summary>
/// <remarks>
/// <para>
/// The Stage frontend draws an application's own layout from its slots when no component is registered for it: stacked when
/// the layout leaves the arrangement to the renderer, and by its flow arrangement otherwise. A screen is shown only where the
/// flow tree in effect - the default one, or the override for the current size class - places the primary slot.
/// </para>
/// <para>
/// This reads the Scene document the frontend reads and follows what it renders: the first web profile, else the first
/// profile, and for each screen the shell that profile gives it - the root template, or the screen's own layout when the
/// profile has no root or the screen opts out with the full-page layout. A layout only another profile uses is not reported.
/// A layout an approved package in that profile declares a component for is left to that component. A component the host
/// registers in the browser is not known here, which is why a report speaks of the fallback rather than of the layout.
/// </para>
/// </remarks>
public static class UndrawnLayouts
{
    /// <summary>
    /// The diagnostic code for a layout the Stage frontend's fallback cannot draw in full.
    /// </summary>
    public const string DiagnosticCode = "STAGE-SCENE-LAYOUT-001";

    const string DefaultPrimarySlot = "content";
    const string FullPage = "FullPage";

    // The layouts the default blueprint draws with its own shell components, whatever the application declares under the name.
    static readonly HashSet<string> _blueprintShells = ["AppShell", "DashboardShell", "MinimalShell", FullPage];
    static readonly string[] _sizeClasses = ["Compact", "Regular"];
    static readonly JsonElement _none = JsonSerializer.SerializeToElement(Array.Empty<string>());

    /// <summary>
    /// Finds the layouts of a Scene document the fallback cannot draw in full.
    /// </summary>
    /// <param name="scene">The Scene document, as the frontend reads it.</param>
    /// <param name="approvedPackages">The packages the application approved; null for none. Only those listed by the rendered profile suppress a finding.</param>
    /// <returns>One entry per layout a screen is shown in and the fallback cannot draw in full, in declaration order.</returns>
    public static IReadOnlyList<UndrawnLayout> In(JsonElement scene, IEnumerable<ScenePackage>? approvedPackages = null)
    {
        if (scene.ValueKind != JsonValueKind.Object) return [];
        var (layouts, packages) = Shown(scene);

        // Scene's resolveComponentName only considers active packages for a bare name. Here only the existence of a match matters.
        var supplied = (approvedPackages ?? [])
            .Where(package => packages.Contains(package.Name))
            .SelectMany(package => package.Components)
            .ToHashSet(StringComparer.Ordinal);
        return
        [
            .. Members(scene, "layouts")
                .Select(layout => (Name: Text(layout, "name"), Layout: layout))
                .Where(_ => _.Name is not null && layouts.Contains(_.Name) && !_blueprintShells.Contains(_.Name) && !supplied.Contains(_.Name))
                .Select(_ => (_.Name, Finding: FindingFor(_.Layout)))
                .Where(_ => _.Finding is not null)
                .Select(_ => new UndrawnLayout(_.Name!, Message(_.Name!, _.Finding!.Value.Problem, _.Finding!.Value.Consequence)))
        ];
    }

    static string Message(string name, string problem, string consequence) =>
        $"Stage's fallback for a layout the application declares cannot draw '{name}' in full: {problem} Unless the host registers a component named '{name}', {consequence}";

    // The shell of each screen under the profile the frontend renders with: Scene's previewProfile and effectiveShellOf.
    static (HashSet<string> Layouts, HashSet<string> Packages) Shown(JsonElement scene)
    {
        var profiles = Members(scene, "uiProfiles").ToList();
        var profile = profiles.Find(candidate => Text(candidate, "targetPlatform") == "web");
        if (profile.ValueKind != JsonValueKind.Object && profiles.Count > 0) profile = profiles[0];
        var root = profile.ValueKind == JsonValueKind.Object && profile.TryGetProperty("root", out var declared) ? declared : default;
        var hasRoot = root.ValueKind == JsonValueKind.Object;
        var rootLayout = hasRoot ? RootLayout(root) : null;
        var layouts = Members(scene, "screens")
            .Select(screen => Text(screen, "layout"))
            .Select(layout => hasRoot && layout != FullPage ? rootLayout : layout)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var packages = profile.ValueKind == JsonValueKind.Object
            ? Members(profile, "packages").Where(package => package.ValueKind == JsonValueKind.String).Select(package => package.GetString()!).ToHashSet(StringComparer.Ordinal)
            : [];
        return (layouts, packages);
    }

    // A root names one of the application's own layouts unless it names a blueprint's, which the blueprint draws.
    static string? RootLayout(JsonElement root) =>
        root.TryGetProperty("template", out var template) && !string.Equals(Text(template, "source"), "Blueprint", StringComparison.OrdinalIgnoreCase)
            ? Text(template, "id")
            : null;

    static (string Problem, string Consequence)? FindingFor(JsonElement layout)
    {
        if (!layout.TryGetProperty("arrangement", out var arrangement) || arrangement.ValueKind != JsonValueKind.Object) return null;
        if (!arrangement.TryGetProperty("root", out var root))
        {
            return ("it draws a flow arrangement or none, and this layout declares another kind.", "every screen shown in it is replaced by an unresolved component.");
        }

        var primary = PrimarySlot(layout);
        if (!Places(root, primary))
        {
            return ($"its flow arrangement does not place the primary slot '{primary}'.", "every screen shown in it is replaced by an unresolved component.");
        }

        var sizes = SizesWithout(arrangement, root, primary);
        return sizes.Count == 0
            ? null
            : ($"its flow arrangement does not place the primary slot '{primary}' at {string.Join("; ", sizes)}.", "the layout is drawn without its screen at those sizes.");
    }

    static string PrimarySlot(JsonElement layout) =>
        Members(layout, "slots")
            .Where(slot => slot.TryGetProperty("primary", out var flag) && flag.ValueKind == JsonValueKind.True)
            .Select(slot => Text(slot, "name"))
            .FirstOrDefault() ?? DefaultPrimarySlot;

    static List<string> SizesWithout(JsonElement arrangement, JsonElement root, string slot) =>
        [
            .. from width in _sizeClasses
               from height in _sizeClasses
               where !Places(FlowTreeAt(arrangement, root, width, height), slot)
               select $"width {width.ToLowerInvariant()}, height {height.ToLowerInvariant()}"
        ];

    // Scene's evaluateFlowArrangement picks the most specific matching override, with the last one winning ties.
    static JsonElement FlowTreeAt(JsonElement arrangement, JsonElement root, string width, string height)
    {
        var best = root;
        var bestSpecificity = -1;
        foreach (var candidate in Members(arrangement, "overrides"))
        {
            var hasWidth = candidate.TryGetProperty("width", out var candidateWidth);
            var hasHeight = candidate.TryGetProperty("height", out var candidateHeight);
            if (!MatchesSize(candidateWidth, width) || !MatchesSize(candidateHeight, height)) continue;

            var specificity = (hasWidth ? 1 : 0) + (hasHeight ? 1 : 0);
            if (specificity < bestSpecificity) continue;

            bestSpecificity = specificity;
            best = candidate.TryGetProperty("root", out var tree) && tree.ValueKind != JsonValueKind.Null ? tree : root;
        }

        return best;
    }

    static bool MatchesSize(JsonElement dimension, string size) =>
        dimension.ValueKind == JsonValueKind.Undefined || (dimension.ValueKind == JsonValueKind.String && dimension.ValueEquals(size));

    static bool Places(JsonElement node, string slot) =>
        node.ValueKind == JsonValueKind.Object && (Text(node, "slotName") == slot || Members(node, "children").Any(child => Places(child, slot)));

    static JsonElement.ArrayEnumerator Members(JsonElement owner, string name) =>
        (owner.TryGetProperty(name, out var members) && members.ValueKind == JsonValueKind.Array ? members : _none).EnumerateArray();

    static string? Text(JsonElement owner, string name) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
