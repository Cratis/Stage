// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// Finds the layouts an application declares and shows its screens in that the Stage frontend cannot draw.
/// </summary>
/// <remarks>
/// The Stage frontend draws an application's own layout from its slots: stacked when the layout leaves the arrangement to
/// the renderer, and by its flow arrangement when that places the primary slot. Any other own layout stays an unresolved
/// component in the browser, with every screen in it hidden. This reads the Scene document the frontend reads, so what is
/// reported when rendering and when admitting a model is what the browser will fail to show.
/// </remarks>
public static class UndrawnLayouts
{
    /// <summary>
    /// The diagnostic code for a layout the Stage frontend cannot draw.
    /// </summary>
    public const string DiagnosticCode = "STAGE-SCENE-LAYOUT-001";

    const string DefaultPrimarySlot = "content";

    // The layouts the default blueprint draws with its own shell components, whatever the application declares under the name.
    static readonly HashSet<string> _blueprintShells = ["AppShell", "DashboardShell", "MinimalShell", "FullPage"];
    static readonly JsonElement _none = JsonSerializer.SerializeToElement(Array.Empty<string>());

    /// <summary>
    /// Finds the undrawable layouts of a Scene document.
    /// </summary>
    /// <param name="scene">The Scene document, as the frontend reads it.</param>
    /// <returns>One entry per layout that is shown and cannot be drawn, in declaration order.</returns>
    public static IReadOnlyList<UndrawnLayout> In(JsonElement scene)
    {
        if (scene.ValueKind != JsonValueKind.Object) return [];
        var shown = Shown(scene);
        return
        [
            .. Members(scene, "layouts")
                .Select(layout => (Name: Text(layout, "name"), Layout: layout))
                .Where(_ => _.Name is not null && shown.Contains(_.Name) && !_blueprintShells.Contains(_.Name))
                .Select(_ => (_.Name, Reason: ReasonFor(_.Layout)))
                .Where(_ => _.Reason is not null)
                .Select(_ => new UndrawnLayout(_.Name!, $"Layout '{_.Name}' cannot be drawn: {_.Reason} Every screen shown in it is replaced by an unresolved component."))
        ];
    }

    // A root template is the shell of every screen; without one each screen is shown in the layout it names.
    static HashSet<string> Shown(JsonElement scene)
    {
        var roots = Members(scene, "uiProfiles")
            .Where(profile => profile.TryGetProperty("root", out var root) && root.ValueKind == JsonValueKind.Object)
            .Select(profile => profile.GetProperty("root"))
            .ToList();
        var names = roots.Count == 0
            ? Members(scene, "screens").Select(screen => Text(screen, "layout"))
            : roots
                .Where(root => root.TryGetProperty("template", out var template) && string.Equals(Text(template, "source"), "Own", StringComparison.OrdinalIgnoreCase))
                .Select(root => Text(root.GetProperty("template"), "id"));
        return names.Where(name => name is not null).ToHashSet(StringComparer.Ordinal)!;
    }

    static string? ReasonFor(JsonElement layout)
    {
        if (!layout.TryGetProperty("arrangement", out var arrangement) || arrangement.ValueKind != JsonValueKind.Object) return null;
        if (!arrangement.TryGetProperty("root", out var root)) return "Stage draws an application's own layout from a flow arrangement or from none, and this one declares another kind.";

        var primary = Members(layout, "slots")
            .Where(slot => slot.TryGetProperty("primary", out var flag) && flag.ValueKind == JsonValueKind.True)
            .Select(slot => Text(slot, "name"))
            .FirstOrDefault() ?? DefaultPrimarySlot;
        return Places(root, primary) ? null : $"its flow arrangement does not place the primary slot '{primary}'.";
    }

    static bool Places(JsonElement node, string slot) =>
        node.ValueKind == JsonValueKind.Object && (Text(node, "slotName") == slot || Members(node, "children").Any(child => Places(child, slot)));

    static JsonElement.ArrayEnumerator Members(JsonElement owner, string name) =>
        (owner.TryGetProperty(name, out var members) && members.ValueKind == JsonValueKind.Array ? members : _none).EnumerateArray();

    static string? Text(JsonElement owner, string name) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
