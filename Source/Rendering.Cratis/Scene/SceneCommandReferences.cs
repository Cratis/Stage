// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Scene;

/// <summary>
/// Rewrites the command references of a composed Scene to the <see cref="SceneCommandKeys">keys</see> its bindings and Stage
/// routes register commands under.
/// </summary>
/// <remarks>
/// Authored Scene source names commands as written. A reference to a command whose name is unique is its key already and is
/// left untouched, so an application without shared command names keeps its Scene byte for byte. A reference to a shared
/// name resolves within the slice whose screen carries it, then that slice's features and module; a reference qualified by a
/// trailing slice path resolves to the one command it names. A reference that does not identify exactly one command is refused.
/// </remarks>
internal static class SceneCommandReferences
{
    /// <summary>
    /// The code of the refusal of an authored command reference that does not identify exactly one of the commands sharing a name.
    /// </summary>
    public const string AmbiguousReferenceCode = "STAGE-SCREEN-008";

    /// <summary>
    /// The code of the refusal of commands that would share one Scene command key.
    /// </summary>
    public const string KeyCollisionCode = "STAGE-SCREEN-009";

    static readonly HashSet<string> _unscanned = new(["sampleDataPacks", "blueprintSampleDataPacks", "uiProfiles", "sampleData"], StringComparer.Ordinal);
    static readonly string[] _builtInComponentPrefixes = ["core:", "Stage:", "Cratis.Components:"];

    /// <summary>
    /// Refuses commands whose allocated keys are equal.
    /// </summary>
    /// <param name="keys">The allocated keys.</param>
    /// <param name="context">The indexed semantic application.</param>
    /// <returns>A refusal per shared key.</returns>
    public static IEnumerable<ArtifactRenderDiagnostic> Collisions(SceneCommandKeys keys, SemanticApplicationContext context) =>
        keys.Collisions.Select(collision => new ArtifactRenderDiagnostic(
            KeyCollisionCode,
            ArtifactRenderDiagnosticSeverity.Error,
            $"Commands {string.Join(", ", collision.Commands.Select(command => $"'{command.Name}'"))} would share the Scene command key '{collision.Key}', so the Scene could not bind each to its own backend command; rename one of them.",
            context.Application.Id));

    /// <summary>
    /// Rewrites the command references of a composed Scene to command keys.
    /// </summary>
    /// <param name="sceneJson">The composed Scene.</param>
    /// <param name="keys">The allocated keys.</param>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="diagnostics">Receives a refusal per ambiguous reference.</param>
    /// <returns>The Scene referring to commands by key; the given text when no reference changes.</returns>
    public static string Resolve(string sceneJson, SceneCommandKeys keys, SemanticApplicationContext context, ICollection<ArtifactRenderDiagnostic> diagnostics)
    {
        if (!keys.HasSharedNames) return sceneJson;

        var document = JsonNode.Parse(sceneJson)!.AsObject();
        var rewriter = new Rewriter(keys, context, diagnostics);
        rewriter.Document(document);

        return rewriter.Changed ? CanonicalSceneJson.Write(document) : sceneJson;
    }

    static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    static JsonArray Items(JsonNode? node) => node as JsonArray ?? [];

    sealed class Rewriter(SceneCommandKeys keys, SemanticApplicationContext context, ICollection<ArtifactRenderDiagnostic> diagnostics)
    {
        public bool Changed { get; private set; }

        public void Document(JsonObject document)
        {
            foreach (var (name, value) in document.ToArray())
            {
                switch (name)
                {
                    case "screens":
                        foreach (var screen in Items(value).OfType<JsonObject>()) Node(screen, ScopeOf(screen));
                        break;

                    case "navigation" when value is JsonObject navigation:
                        Navigation(navigation);
                        break;

                    case "structure":
                        if (value?["modules"] is JsonArray modules) Structure(modules, []);
                        break;

                    default:
                        if (name == CommandFieldChoices.PropertyName)
                        {
                            if (value is JsonObject choices) FieldChoices(document, choices);
                        }
                        else if (!_unscanned.Contains(name))
                        {
                            Node(value, []);
                        }

                        break;
                }
            }
        }

        static bool IsBuiltIn(string component) =>
            CommandFormComponents.Names.Contains(component) || _builtInComponentPrefixes.Any(prefix => component.StartsWith(prefix, StringComparison.Ordinal));

        // A toolbar button and an action toolbar item name their command as a target; every other target - a navigation
        // destination, a state variable, a query result - is not a command.
        static bool IsCommandReference(JsonObject holder, string name) => name switch
        {
            "command" or "forCommand" => true,
            "target" => Text(holder["kind"]) == "Action",
            _ => false
        };

        string[] ScopeOf(JsonObject screen) =>
            keys.ScopeOf(Text(screen["name"]), [.. Items(screen["path"]).Select(Text).OfType<string>()], Text(screen["owner"]));

        // A module's navigation resolves within that module; the application's navigation resolves application-wide.
        void Navigation(JsonObject navigation)
        {
            foreach (var (name, value) in navigation.ToArray())
            {
                if (name != "modules")
                {
                    Node(value, []);
                    continue;
                }

                foreach (var module in Items(value).OfType<JsonObject>()) Node(module, Text(module["module"]) is { } moduleName ? [moduleName] : []);
            }
        }

        // Every element, action, form and outlet item is visited wherever the Scene nests it - slots, arrangements, content,
        // item templates, outlet levels, bindings and outcomes. Only the members the Scene model gives a command reference are
        // rewritten; an extension component's own properties and inputs are its data and are left as authored.
        void Node(JsonNode? node, string[] scope)
        {
            switch (node)
            {
                case JsonArray array:
                    foreach (var item in array) Node(item, scope);
                    break;

                case JsonObject holder:
                    var extension = Text(holder["componentName"]) is { } component && !IsBuiltIn(component);
                    foreach (var (name, value) in holder.ToArray())
                    {
                        if (name == "inputs") continue;
                        if (extension && name == "properties")
                        {
                            NestedElements(value, scope);
                        }
                        else if (IsCommandReference(holder, name) && Text(value) is { } reference)
                        {
                            Reference(holder, name, reference, scope);
                        }
                        else
                        {
                            Node(value, scope);
                        }
                    }

                    break;
            }
        }

        // An element nested in an extension's properties is still an element of the screen.
        void NestedElements(JsonNode? node, string[] scope)
        {
            switch (node)
            {
                case JsonObject element when element["componentName"] is not null:
                    Node(element, scope);
                    break;

                case JsonObject data:
                    foreach (var (_, value) in data) NestedElements(value, scope);
                    break;

                case JsonArray array:
                    foreach (var item in array) NestedElements(item, scope);
                    break;
            }
        }

        void Reference(JsonObject holder, string property, string reference, string[] scope)
        {
            if (Rewrite(reference, scope) is { } key) holder[property] = key;
        }

        // A slice node in the application structure names the command it accepts; it resolves within that slice.
        void Structure(JsonArray nodes, string[] parent)
        {
            foreach (var node in nodes.OfType<JsonObject>())
            {
                string[] segments = [.. parent, Text(node["id"]) ?? Text(node["name"]) ?? string.Empty];
                if (Text(node["command"]) is { } reference && Rewrite(reference, segments) is { } key) node["command"] = key;
                if (node["features"] is JsonArray features) Structure(features, segments);
                if (node["slices"] is JsonArray slices) Structure(slices, segments);
            }
        }

        // The authored field choices are keyed by the command their form submits; they follow it to its key.
        void FieldChoices(JsonObject document, JsonObject choices)
        {
            var renamed = choices.Select(entry => (Key: Rewrite(entry.Key, []) ?? entry.Key, entry.Value)).ToArray();
            if (renamed.Select(entry => entry.Key).SequenceEqual(choices.Select(entry => entry.Key), StringComparer.Ordinal)) return;

            document[CommandFieldChoices.PropertyName] = new JsonObject(renamed.Select(entry => new KeyValuePair<string, JsonNode?>(entry.Key, entry.Value?.DeepClone())));
        }

        string? Rewrite(string reference, string[] scope)
        {
            var resolution = keys.Resolve(reference, scope);
            if (resolution.IsAmbiguous)
            {
                var place = scope.Length == 0 ? "the application" : $"'{string.Join('.', scope)}'";
                diagnostics.Add(new(
                    AmbiguousReferenceCode,
                    ArtifactRenderDiagnosticSeverity.Error,
                    $"The authored Scene reference to command '{reference}' in {place} does not identify exactly one of the commands sharing that name ({string.Join(", ", resolution.Candidates.Select(candidate => $"'{candidate}'"))}); reference it from a screen of the slice that declares it, or qualify it with that slice's path.",
                    context.Application.Id));
                return null;
            }

            if (resolution.Key is null) return null;
            Changed = true;
            return resolution.Key;
        }
    }
}
