// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Scene.Model.Elements;
using Cratis.Scene.Model.Elements.Panels;
using Cratis.Scene.Model.Screens;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Scene;
using Bindings = (Cratis.Stage.Contracts.Scene.ScreenDataFilters.Bindings? Filters, Cratis.Stage.Contracts.Scene.ScreenTitleBindings.Binding? Title);

namespace Cratis.Stage.Api;

internal static class HostScreenDataFilters
{
    internal static SceneApplication Apply(SceneApplication scene, SemanticApplication application)
    {
        // The semantic Host exposes modeled names verbatim.
        var lookup = new ScreenDataLookup(application);
        var filters = new ScreenDataFilters(lookup, name => name);
        var titles = new ScreenTitleBindings(lookup, name => name);
        return scene with { Screens = [.. scene.Screens.Select(screen => Apply(screen, filters, titles))] };
    }

    static Screen Apply(Screen screen, ScreenDataFilters filters, ScreenTitleBindings titles)
    {
        Bindings bindings = (filters.ForScreen(screen.Name, screen.Path, screen.Owner), titles.ForScreen(screen.Name, screen.Path, screen.Owner));
        if (bindings is (null, null)) return screen;

        var content = Slots(screen.SlotContent, bindings);
        var contributions = screen.Contributions.Select(contribution => contribution with { Content = Apply(contribution.Content, bindings) }).ToArray();
        bindings.Filters?.EnsureAttached();
        return screen with { SlotContent = content, Contributions = contributions };
    }

    static Dictionary<string, IReadOnlyList<SceneElement>> Slots(IReadOnlyDictionary<string, IReadOnlyList<SceneElement>> slots, Bindings bindings) =>
        slots.ToDictionary(slot => slot.Key, slot => (IReadOnlyList<SceneElement>)[.. slot.Value.Select(element => Apply(element, bindings))]);

    static SceneElement Apply(SceneElement element, Bindings bindings) => element switch
    {
        ExternalComponent component => component with { Properties = Properties(component, bindings), Slots = Slots(component.Slots, bindings) },
        Panel panel => panel with { Children = [.. panel.Children.Select(child => Apply(child, bindings))] },
        ContentControl control => control with { Content = Apply(control.Content, bindings) },
        ItemsControl items => items with { ItemTemplate = Apply(items.ItemTemplate, bindings) },
        _ => element
    };

    static IReadOnlyDictionary<string, object?> Properties(ExternalComponent component, Bindings bindings)
    {
        if (component.ComponentName != "core:data") return component.Properties;

        var query = component.Properties.GetValueOrDefault("query") as string;
        var by = component.Properties.GetValueOrDefault("by") as string;
        var arguments = bindings.Filters?.ForData(query, by);
        var title = bindings.Title?.ForData(query, by);
        if (arguments is null && title is null) return component.Properties;

        var properties = new Dictionary<string, object?>(component.Properties, StringComparer.Ordinal);
        if (arguments is not null) properties["filters"] = arguments;
        if (title is not null) properties["titleFrom"] = title;
        return properties;
    }
}
