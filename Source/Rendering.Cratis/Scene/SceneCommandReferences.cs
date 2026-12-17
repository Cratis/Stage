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
/// trailing slice path resolves to the one command it names. A reference that still names several commands is refused.
/// </remarks>
internal static class SceneCommandReferences
{
    /// <summary>
    /// The code of the refusal of an authored command reference that names several commands.
    /// </summary>
    public const string AmbiguousReferenceCode = "STAGE-SCREEN-008";

    /// <summary>
    /// The code of the refusal of commands that would share one Scene command key.
    /// </summary>
    public const string KeyCollisionCode = "STAGE-SCREEN-009";

    static readonly HashSet<string> _unscanned = new(["sampleDataPacks", "blueprintSampleDataPacks", "uiProfiles", "sampleData", "structure", CommandFieldChoices.PropertyName], StringComparer.Ordinal);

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
        var owners = context.AllSlices.Select(SceneCommandKeys.Segments)
            .GroupBy(segments => string.Join('.', segments), StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
        var rewriter = new Rewriter(keys, owners, context, diagnostics);
        rewriter.Document(document);

        return rewriter.Changed ? CanonicalSceneJson.Write(document) : sceneJson;
    }

    static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    sealed class Rewriter(SceneCommandKeys keys, IReadOnlyDictionary<string, string[]> owners, SemanticApplicationContext context, ICollection<ArtifactRenderDiagnostic> diagnostics)
    {
        public bool Changed { get; private set; }

        public void Document(JsonObject document)
        {
            foreach (var (name, value) in document.ToArray())
            {
                if (name == "screens" && value is JsonArray screens)
                {
                    foreach (var screen in screens.OfType<JsonObject>()) Node(screen, ScopeOf(screen));
                }
                else if (!_unscanned.Contains(name))
                {
                    Node(value, []);
                }
            }

            if (document["structure"]?["modules"] is JsonArray modules) Structure(modules, []);
            if (document[CommandFieldChoices.PropertyName] is JsonObject choices) FieldChoices(document, choices);
        }

        static bool IsCommandReference(JsonObject element, string name) => name switch
        {
            "command" or "forCommand" => true,
            "target" => Text(element["kind"]) == "Action",
            _ => false
        };

        string[] ScopeOf(JsonObject screen) =>
            Text(screen["owner"]) is { } owner && owners.TryGetValue(owner, out var segments)
                ? segments
                : [.. (screen["path"] as JsonArray ?? []).Select(Text).OfType<string>()];

        void Node(JsonNode? node, string[] scope)
        {
            switch (node)
            {
                case JsonArray array:
                    foreach (var item in array) Node(item, scope);
                    break;

                case JsonObject element:
                    foreach (var (name, value) in element.ToArray())
                    {
                        if (_unscanned.Contains(name)) continue;
                        if (IsCommandReference(element, name) && Text(value) is { } reference)
                        {
                            if (Rewrite(reference, scope) is { } key) element[name] = key;
                        }
                        else
                        {
                            Node(value, scope);
                        }
                    }

                    break;
            }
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
                    $"The authored Scene reference to command '{reference}' in {place} names several commands ({string.Join(", ", resolution.Candidates.Select(candidate => $"'{candidate}'"))}); reference it from a screen of the slice that declares it, or qualify it with that slice's path.",
                    context.Application.Id));
                return null;
            }

            if (resolution.Key is null) return null;
            Changed = true;
            return resolution.Key;
        }
    }
}
