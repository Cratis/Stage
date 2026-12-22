// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Scene.Model;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Semantics;
using SceneElements = Cratis.Scene.Model.Elements;
using SceneScreens = Cratis.Scene.Model.Screens;

namespace Cratis.Stage.Api;

/// <summary>
/// Builds the Scene a model implies when the Screenplay document declares no <c language="csharp">screen</c> of its own.
/// </summary>
/// <remarks>
/// A document that declares its own screens keeps them exactly as written. Otherwise, one screen per slice
/// shows its read model and command. Elements carry the artifact's emitted type name so the host can attach
/// the route actually registered for it rather than guessing a URL. When no layout is authored, screens
/// leave the layout name empty so Scene selects the installed blueprint's default shell.
/// </remarks>
public static class SceneSynthesizer
{
    /// <summary>
    /// The property every synthesized element carries the modeled artifact's emitted type name in.
    /// </summary>
    public const string TypeNameProperty = SceneElementProperties.TypeName;

    /// <summary>
    /// The property the host writes the resolved API route into.
    /// </summary>
    public const string RouteProperty = SceneElementProperties.Route;

    /// <summary>
    /// The property a command element carries its JSON schema in, so a frontend can build its form.
    /// </summary>
    public const string SchemaProperty = SceneElementProperties.Schema;

    static readonly JsonSerializerOptions _responseContractJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>
    /// Synthesizes the screens an event model implies.
    /// </summary>
    /// <param name="scene">The translated scene, which decides whether anything is synthesized at all.</param>
    /// <param name="model">The event model to derive screens from.</param>
    /// <returns>The scene to serve: the translated one when it declares screens, otherwise one with synthesized screens.</returns>
    public static SceneApplication Synthesize(SceneApplication scene, EventModel model)
    {
        var slices = StageModelWalker.Slices(model).ToArray();
        var commands = slices
            .Where(located => located.Slice.Command is not null)
            .ToDictionary(
                located => located.Slice.Command!.Name,
                located => CommandFormRuntimeMetadata.FromSchema(located.Slice.Command!.Name, located.Slice.Command!.Schema),
                StringComparer.Ordinal);
        var enriched = CommandFormRuntimeMetadata.Apply(scene, commands);

        return Synthesize(
            enriched,
            slices.Select(located => new SynthesizedSlice(
                located.Slice.Name,
                located.TypeNamespace,
                SynthesizedSceneContent.For(
                    located.Slice.Name,
                    located.TypeNamespace,
                    located.Slice.ReadModel?.Name,
                    located.Slice.ReadModel?.Schema,
                    located.Slice.Command?.Name,
                    located.Slice.Command is null ? null : commands[located.Slice.Command.Name]))));
    }

    /// <summary>
    /// Synthesizes the screens an executable semantic model implies without a legacy event-model projection.
    /// </summary>
    /// <param name="scene">The translated authored presentation, preserved when it declares screens.</param>
    /// <param name="model">The executable semantic model to derive screens from.</param>
    /// <returns>The authored scene, or the same default screen composition used for an event model.</returns>
    public static SceneApplication Synthesize(SceneApplication scene, ExecutableSemanticModel model)
    {
        var slices = SemanticModelWalker.Slices(model).ToArray();
        var readModels = slices.SelectMany(located => located.Slice.ReadModels).ToDictionary(readModel => readModel.Id);
        var diagnostics = new global::Cratis.Scene.Screenplay.ConversionDiagnostics();
        var choices = CommandFieldChoices.Read(scene);
        var commandKeys = CommandSceneKeys.Allocate(model.Application);
        var keys = commandKeys.Keys;

        // Each command's form metadata carries the field choices of its own key, so commands sharing a name across modules keep
        // their own pickers. Diagnostics are reported once per name, as the scene's forms reference commands by name.
        var forms = slices
            .SelectMany(located => located.Slice.Commands.Select(command => (Command: command, located.TypeNamespace)))
            .GroupBy(entry => entry.Command.Name, StringComparer.Ordinal)
            .SelectMany(group => group.Select((entry, index) => (entry.Command, entry.TypeNamespace, Schema: CommandFormSchemas.For(
                model.Application,
                entry.Command.Properties.Where(property => !property.IsGenerated),
                index == 0 ? diagnostics : new global::Cratis.Scene.Screenplay.ConversionDiagnostics(),
                group.Key,
                SourceLocation.Start,
                choices.GetValueOrDefault(keys[entry.Command.Id])))))
            .Where(entry => entry.Schema is not null)
            .Select(entry => (entry.Command, Metadata: CommandFormRuntimeMetadata.FromSchema(
                keys[entry.Command.Id],
                entry.Schema!,
                keys[entry.Command.Id] == entry.Command.Name ? null : $"{entry.TypeNamespace}.{ModelNaming.ToIdentifier(entry.Command.Name)}")))
            .ToArray();
        var commandForms = forms.ToDictionary(entry => entry.Command.Id, entry => entry.Metadata);
        var commands = forms.ToDictionary(entry => keys[entry.Command.Id], entry => entry.Metadata, StringComparer.Ordinal);
        scene = ResponseMemberNames.Apply(scene, ResponseMember);
        var enriched = CommandFormRuntimeMetadata.Apply(scene, commands, commandKeys);
        enriched = ToolbarCommandReferences.Apply(enriched, commandKeys);
        var schemas = ToolbarSchemas(enriched, model.Application, slices.SelectMany(located => located.Slice.Commands), commandKeys, commands, diagnostics);
        enriched = enriched with
        {
            CommandSchemas = schemas,
            ConversionDiagnostics = [.. scene.ConversionDiagnostics, .. diagnostics.All],
            ResponseContracts = new CommandResponseContracts(model.Application).From(
                new JsonObject { ["screens"] = JsonSerializer.SerializeToNode(scene.Screens, _responseContractJson) },
                ResponseMember,
                property => property.Name,
                command => keys[command.Id])
        };

        return Synthesize(enriched, slices.Select(located =>
        {
            var slice = located.Slice;
            var readModelId = slice.Projections.FirstOrDefault()?.ReadModel ?? slice.Queries.FirstOrDefault()?.ReadModel;
            var readModel = readModelId is { } id ? readModels[id] : null;
            var command = slice.Commands.FirstOrDefault();

            return new SynthesizedSlice(slice.Name, located.TypeNamespace, SynthesizedSceneContent.For(
                slice.Name,
                located.TypeNamespace,
                readModel?.Name,
                readModel is null ? null : SemanticSchemas.Schema(readModel.Properties, model.Application),
                command?.Name,
                command is null ? null : commandForms.GetValueOrDefault(command.Id),
                ColumnOptions(model.Application, readModel?.Properties ?? [])));
        }));
    }

    static IReadOnlyDictionary<string, string>? ToolbarSchemas(
        SceneApplication scene,
        SemanticApplication application,
        IEnumerable<SemanticCommand> commands,
        CommandSceneKeys commandKeys,
        IReadOnlyDictionary<string, CommandFormRuntimeCommand> forms,
        global::Cratis.Scene.Screenplay.ConversionDiagnostics diagnostics)
    {
        var actions = ToolbarChoiceSchemas.ItemActions(JsonSerializer.SerializeToNode(scene, SceneJson.Options)!).ToArray();
        if (actions.Length == 0) return scene.CommandSchemas;

        var properties = commands.ToDictionary(command => commandKeys.Keys[command.Id], command => command.Properties, StringComparer.Ordinal);
        var schemas = forms.ToDictionary(entry => entry.Key, entry => entry.Value.Schema, StringComparer.Ordinal);
        foreach (var (action, command) in actions)
        {
            if (properties.TryGetValue(command, out var inputs) && ToolbarChoiceSchemas.For(application, command, action["choices"], inputs, diagnostics) is { } choice)
            {
                schemas[choice.Key] = choice.Value;
            }
        }

        return schemas;
    }

    static Dictionary<string, IReadOnlyList<string>> ColumnOptions(SemanticApplication application, IEnumerable<SemanticProperty> properties) => properties
        .Where(property => !property.Type.IsCollection)
        .Select(property => (property.Name, Concept: application.Concepts.FirstOrDefault(concept => property.Type.Target == concept.Id && !concept.Values.IsEmpty)))
        .Where(entry => entry.Concept is not null)
        .ToDictionary(entry => entry.Name, entry => (IReadOnlyList<string>)entry.Concept!.Values, StringComparer.Ordinal);

    static SceneApplication Synthesize(SceneApplication scene, IEnumerable<SynthesizedSlice> slices)
    {
        if (scene.Screens.Count > 0)
        {
            return scene;
        }

        var layoutName = scene.Layouts.Count > 0 ? scene.Layouts[0].Name : string.Empty;
        var screens = new List<SceneScreens.Screen>();
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var slice in slices.Where(slice => slice.Content.Count > 0))
        {
            screens.Add(new SceneScreens.Screen(
                UniqueName(slice, names),
                layoutName,
                new Dictionary<string, IReadOnlyList<SceneElements.SceneElement>>(StringComparer.Ordinal)
                {
                    [DefaultLayout.ContentSlotName] = slice.Content
                },
                [],
                []));
        }

        return scene with { Screens = screens };
    }

    static string ResponseMember(string name) => JsonNamingPolicy.CamelCase.ConvertName(GeneratedPascalCase.From(name));

    static string UniqueName(SynthesizedSlice slice, HashSet<string> taken)
    {
        if (taken.Add(slice.Name))
        {
            return slice.Name;
        }

        // Two slices in different features may share a name. The trailing namespace segments disambiguate them.
        var qualified = string.Join('.', slice.TypeNamespace.Split('.').TakeLast(2));
        var candidate = qualified;
        var suffix = 2;
        while (!taken.Add(candidate))
        {
            candidate = $"{qualified} ({suffix++})";
        }

        return candidate;
    }

    sealed record SynthesizedSlice(string Name, string TypeNamespace, IReadOnlyList<SceneElements.SceneElement> Content);
}
