// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Scene.Model;
using Cratis.Scene.Model.Outlets;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// Builds schemas for toolbar choices without changing the same command's standalone form.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "MA0182:Internal type is apparently never used", Justification = "Used by the Stage host and renderer through InternalsVisibleTo.")]
internal static class ToolbarChoiceSchemas
{
    internal static IEnumerable<(JsonObject Action, string Command)> ItemActions(JsonNode node)
    {
        if (node is JsonObject action && ItemCommand(action) is { } name)
        {
            yield return (action, name);
        }

        var children = node switch
        {
            JsonObject obj => obj.Select(entry => entry.Value),
            JsonArray array => array,
            _ => []
        };
        foreach (var child in children.OfType<JsonNode>())
        {
            foreach (var found in ItemActions(child)) yield return found;
        }
    }

    internal static KeyValuePair<string, string>? For(
        SemanticApplication application,
        string command,
        JsonNode? encodedChoices,
        IEnumerable<SemanticProperty> properties,
        global::Cratis.Scene.Screenplay.ConversionDiagnostics diagnostics,
        Func<SemanticProperty, string>? wireName = null)
    {
        if (encodedChoices is not JsonArray { Count: > 0 }) return null;

        var choices = encodedChoices.Deserialize<ActionInputChoice[]>(SceneJson.Options)!;

        var inputs = properties.Where(property => !property.IsGenerated).ToArray();
        var names = inputs.ToDictionary(property => property.Name, property => wireName?.Invoke(property) ?? property.Name, StringComparer.Ordinal);
        var pickerChoices = choices.Where(choice => names.ContainsKey(choice.Property)).ToDictionary(
            choice => names[choice.Property],
            choice => (choice.Query.Split('.')[^1], choice.Show),
            StringComparer.Ordinal);
        var schema = CommandFormSchemas.For(application, inputs.Select(property => property with { Name = names[property.Name] }), diagnostics, command, SourceLocation.Start, pickerChoices, wireName);
        if (schema is null) return null;

        // The command, input, query, and label are Screenplay names. A pipe is not legal in any of them.
        var key = string.Join('|', new[] { command }.Concat(choices.SelectMany(choice => new[] { choice.Property, choice.Query, choice.Show })));
        return new(key, schema);
    }

    static string? ItemCommand(JsonObject action) =>
        ReadString(action["kind"]) == "button" && ReadString(action["subject"]) == "item" ? ReadString(action["command"]) : null;

    static string? ReadString(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
