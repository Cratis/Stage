// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Scene.Model.Outlets;
using Cratis.Scene.Model.Screens;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Stage.Contracts.Scene;
using SceneElements = Cratis.Scene.Model.Elements;

namespace Cratis.Stage.Api;

/// <summary>
/// Gives toolbar buttons on a runtime screen the same scoped command key as their schemas and routes.
/// </summary>
static class ToolbarCommandReferences
{
    internal static SceneApplication Apply(SceneApplication scene, CommandSceneKeys keys) => !keys.HasSharedNames ? scene : scene with
    {
        Screens = [.. scene.Screens.Select(screen => Apply(screen, keys))]
    };

    static Screen Apply(Screen screen, CommandSceneKeys keys)
    {
        var scope = keys.ScopeOf(screen.Name, screen.Path, screen.Owner);
        return screen with
        {
            SlotContent = screen.SlotContent.ToDictionary(slot => slot.Key, slot => Elements(slot.Value), StringComparer.Ordinal),
            Contributions = [.. screen.Contributions.Select(contribution => contribution with { Content = Element(contribution.Content) })],
            OutletContributions = screen.OutletContributions is { } outlets
                ? [.. outlets.Select(outlet => outlet with { Items = Items(outlet.Items) })]
                : null
        };

        IReadOnlyList<SceneElements.SceneElement> Elements(IReadOnlyList<SceneElements.SceneElement> elements) => [.. elements.Select(Element)];

        SceneElements.SceneElement Element(SceneElements.SceneElement element)
        {
            if (element is not SceneElements.ExternalComponent component) return element;

            var slots = component.Slots.ToDictionary(slot => slot.Key, slot => Elements(slot.Value), StringComparer.Ordinal);
            if (component.ComponentName != ScreenDirectiveConverter.OutletItemsComponent ||
                component.Properties.GetValueOrDefault("items") is not IEnumerable<OutletItem> items)
            {
                return component with { Slots = slots };
            }

            var properties = new Dictionary<string, object?>(component.Properties, StringComparer.Ordinal) { ["items"] = Items(items) };
            return component with { Properties = properties, Slots = slots };
        }

        IReadOnlyList<OutletItem> Items(IEnumerable<OutletItem> items) => [.. items.Select(Item)];

        OutletItem Item(OutletItem item) => item switch
        {
            OutletGroup group => group with { Items = Items(group.Items) },
            OutletButton { Command: { } command } button when keys.Resolve(command, scope).Key is { } key => button with { Command = key },
            _ => item
        };
    }
}
