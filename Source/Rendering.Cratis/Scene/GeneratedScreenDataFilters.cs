// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Scene;

internal static class GeneratedScreenDataFilters
{
    internal static void Apply(JsonObject document, SemanticApplication application)
    {
        if (document["screens"] is not JsonArray screens) return;

        // The generated parameter uses a C# escape; Arc sees its reflected name, without the escape.
        var filters = new ScreenDataFilters(application, Identifiers.ToCamelCase);
        foreach (var screen in screens.OfType<JsonObject>())
        {
            var path = screen["path"] is JsonArray segments ? segments.Select(segment => segment!.GetValue<string>()).ToArray() : null;
            if (filters.ForScreen(screen["name"]!.GetValue<string>(), path, screen["owner"]?.GetValue<string>()) is not { } bindings) continue;

            Attach(screen, bindings);
            bindings.EnsureAttached();
        }
    }

    static void Attach(JsonNode? node, ScreenDataFilters.Bindings bindings)
    {
        if (node is JsonArray array)
        {
            foreach (var child in array) Attach(child, bindings);
        }
        else if (node is JsonObject element)
        {
            if (element["componentName"]?.GetValue<string>() == "core:data" && element["properties"] is JsonObject properties &&
                bindings.ForData(properties["query"]?.GetValue<string>(), properties["by"]?.GetValue<string>()) is { } arguments)
            {
                properties["filters"] = JsonSerializer.SerializeToNode(arguments);
            }

            foreach (var child in element) Attach(child.Value, bindings);
        }
    }
}
