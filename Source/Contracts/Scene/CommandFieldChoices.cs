// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Syntax;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// Carries authored query choices from Scene conversion to the producers of command schemas.
/// </summary>
internal static class CommandFieldChoices
{
    internal const string PropertyName = "fieldChoices";

    static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, (string Query, string Show)>> _empty =
        new Dictionary<string, IReadOnlyDictionary<string, (string Query, string Show)>>(StringComparer.Ordinal);

    internal static SceneApplication Attach(SceneApplication scene, ApplicationSyntax application)
    {
        var commands = new Dictionary<string, IReadOnlyDictionary<string, (string Query, string Show)>>(StringComparer.Ordinal);
        foreach (var form in application.Modules.SelectMany(module => module.Forms ?? []).DistinctBy(form => form.For.Split('.')[^1], StringComparer.Ordinal))
        {
            var fields = new Dictionary<string, (string Query, string Show)>(StringComparer.Ordinal);
            foreach (var field in form.Fields)
            {
                if (field.Choices is { } choice)
                {
                    fields.TryAdd(field.Property.Split('.')[0], (choice.Query.Split('.')[^1], choice.Show));
                }
            }

            if (fields.Count > 0) commands.Add(form.For.Split('.')[^1], fields);
        }

        return commands.Count == 0 ? scene : new SceneWithFieldChoices(scene, commands);
    }

    internal static IReadOnlyDictionary<string, IReadOnlyDictionary<string, (string Query, string Show)>> Read(SceneApplication scene) =>
        scene is SceneWithFieldChoices withChoices ? withChoices.Choices : _empty;

    internal static void Write(SceneApplication scene, JsonObject document)
    {
        if (scene is not SceneWithFieldChoices withChoices) return;

        var commands = new JsonObject();
        foreach (var (command, fields) in withChoices.Choices)
        {
            var choices = new JsonObject();
            foreach (var (property, (query, show)) in fields)
            {
                choices[property] = new JsonObject { ["query"] = query, ["show"] = show };
            }
            commands[command] = choices;
        }
        document[PropertyName] = commands;
    }

    internal static IReadOnlyDictionary<string, IReadOnlyDictionary<string, (string Query, string Show)>> Read(JsonObject document)
    {
        var commands = new Dictionary<string, IReadOnlyDictionary<string, (string Query, string Show)>>(StringComparer.Ordinal);
        if (document[PropertyName] is not JsonObject choices) return commands;

        foreach (var (command, value) in choices)
        {
            if (value is not JsonObject fields) continue;
            var commandChoices = ReadFields(fields);
            if (commandChoices.Count > 0) commands.Add(command, commandChoices);
        }

        return commands;
    }

    static Dictionary<string, (string Query, string Show)> ReadFields(JsonObject fields)
    {
        var choices = new Dictionary<string, (string Query, string Show)>(StringComparer.Ordinal);
        foreach (var (property, field) in fields)
        {
            if (field is not JsonObject choice) continue;
            if (StringMember(choice, "query") is { } query && StringMember(choice, "show") is { } show)
            {
                choices.Add(property, (query, show));
            }
        }
        return choices;
    }

    static string? StringMember(JsonObject value, string member) =>
        value[member] is JsonValue property && property.TryGetValue<string>(out var text) ? text : null;

    // Scene has no application-level extension slot. A derived record keeps the sidecar on Scene's `with`
    // copies; Stage's canonical serializer is the only writer of the additional JSON member.
    sealed record SceneWithFieldChoices : SceneApplication
    {
        internal SceneWithFieldChoices(SceneApplication scene, IReadOnlyDictionary<string, IReadOnlyDictionary<string, (string Query, string Show)>> choices)
            : base(scene) => Choices = choices;

        internal IReadOnlyDictionary<string, IReadOnlyDictionary<string, (string Query, string Show)>> Choices { get; }
    }
}
