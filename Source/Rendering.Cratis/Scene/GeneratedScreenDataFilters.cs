// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Rendering.Cratis.Naming;
using Bindings = (Cratis.Stage.Contracts.Scene.ScreenDataFilters.Bindings? Filters, Cratis.Stage.Contracts.Scene.ScreenTitleBindings.Binding? Title);

namespace Cratis.Stage.Rendering.Cratis.Scene;

internal static class GeneratedScreenDataFilters
{
    internal static void Apply(JsonObject document, SemanticApplication application)
    {
        if (document["screens"] is not JsonArray screens) return;

        // The generated parameter uses a C# escape; Arc sees its reflected name, without the escape.
        var lookup = new ScreenDataLookup(application);
        var filters = new ScreenDataFilters(lookup, Identifiers.ToCamelCase);
        var titles = new ScreenTitleBindings(lookup, Identifiers.ToCamelCase);
        foreach (var screen in screens.OfType<JsonObject>())
        {
            var path = screen["path"] is JsonArray segments ? segments.Select(segment => segment!.GetValue<string>()).ToArray() : null;
            var name = screen["name"]!.GetValue<string>();
            var owner = screen["owner"]?.GetValue<string>();
            Bindings bindings = (filters.ForScreen(name, path, owner), titles.ForScreen(name, path, owner));
            if (bindings is (null, null)) continue;

            Attach(screen, bindings);
            bindings.Filters?.EnsureAttached();
        }
    }

    static void Attach(JsonNode? node, Bindings bindings)
    {
        if (node is JsonArray array)
        {
            foreach (var child in array) Attach(child, bindings);
        }
        else if (node is JsonObject element)
        {
            if (element["componentName"]?.GetValue<string>() == "core:data" && element["properties"] is JsonObject properties)
            {
                var query = properties["query"]?.GetValue<string>();
                var by = properties["by"]?.GetValue<string>();
                if (bindings.Filters?.ForData(query, by) is { } arguments) properties["filters"] = JsonSerializer.SerializeToNode(arguments);
                if (bindings.Title?.ForData(query, by) is { } title) properties["titleFrom"] = title;
            }

            foreach (var child in element) Attach(child.Value, bindings);
        }
    }
}
