// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Contracts.Screenplay;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Semantics;
using SceneElements = Cratis.Scene.Model.Elements;

namespace Cratis.Stage.Rendering.Cratis.Scene;

/// <summary>
/// Plans the Scene document a generated application's Stage runtime renders: the composed
/// <c language="json">scene.json</c> with the command form metadata a live Stage adds to the Scene it serves.
/// </summary>
/// <remarks>
/// <para>
/// A live Stage serves the authored Scene with every command form and command action carrying its command's schema
/// and fields, and with the screen's forms placed in its <c language="json">forms</c> slot. The runtime builds native
/// forms from exactly that, so a generated application has to run the same document or its forms would differ
/// from the live ones. The schema and fields come from <see cref="CommandFormSchemas"/>, which the live Stage uses
/// too; this applies them to the composed document in the same places the live Stage does.
/// </para>
/// <para>
/// Routes are deliberately not written here. A generated application's routes are whatever its generated Arc
/// proxies register, which the runtime reads from <c language="shell">src/stage.ts</c>; a route guessed at planning time
/// could drift from the one the backend actually serves.
/// </para>
/// </remarks>
internal static class StageSceneDocument
{
    /// <summary>
    /// The planned artifact path.
    /// </summary>
    public const string RelativePath = "src/stage-scene.json";

    const string CommandFormComponent = "Stage:commandForm";
    const string FormsSlot = "forms";

    /// <summary>
    /// Renders the runtime document from the composed Scene payload.
    /// </summary>
    /// <param name="sceneJson">The composed <c language="json">scene.json</c> text.</param>
    /// <param name="context">The indexed semantic application the commands come from.</param>
    /// <returns>The canonical runtime document.</returns>
    /// <exception cref="InvalidArtifactRenderContract">A command schema cannot be converted faithfully.</exception>
    public static string Render(string sceneJson, SemanticApplicationContext context) => Render(sceneJson, context, null);

    internal static string Render(string sceneJson, SemanticApplicationContext context, ICollection<ArtifactRenderDiagnostic>? warnings)
    {
        var document = JsonNode.Parse(sceneJson)!.AsObject();
        var choices = CommandFieldChoices.Read(document);
        document.Remove(CommandFieldChoices.PropertyName);
        var diagnostics = new global::Cratis.Scene.Screenplay.ConversionDiagnostics();
        var creation = new SemanticListCreation(context.Application);
        var keys = SceneCommandKeys.For(context);
        var schemas = context.Commands.Values
            .Where(command => !context.OmittedOwners.Contains(command.Id))
            .GroupBy(command => keys[command.Id], StringComparer.Ordinal)
            .Select(group =>
            {
                var properties = group.First().Properties.Where(property => !property.IsGenerated).ToArray();

                // Contracts serves semantic Host names. Only this generated application's transport uses CLR escapes.
                var names = properties.ToDictionary(property => property.Name, context.MemberNames.WireProperty, StringComparer.Ordinal);
                var commandChoices = choices.GetValueOrDefault(group.Key);
                var wireChoices = commandChoices?.Where(choice => names.ContainsKey(choice.Key))
                    .ToDictionary(choice => names[choice.Key], choice => choice.Value, StringComparer.Ordinal);
                var schema = CommandFormSchemas.For(context.Application, properties.Select(property => property with { Name = names[property.Name] }), new global::Cratis.Scene.Screenplay.ConversionDiagnostics(), group.Key, SourceLocation.Start, wireChoices, context.MemberNames.WireProperty);
                var fieldSchema = CommandFormSchemas.For(context.Application, properties, diagnostics, group.Key, SourceLocation.Start, commandChoices);
                var creates = creation.Creates(group.First(), diagnostics, group.Key);
                return (Name: group.Key, Schema: SchemaSynthesizer.WithCreationIntent(schema!, creates), FieldSchema: fieldSchema, Names: names, Creates: creates);
            })
            .ToArray();
        if (diagnostics.HasErrors)
        {
            throw new InvalidArtifactRenderContract(string.Join(Environment.NewLine, diagnostics.All.Select(error => $"{error.Code}: {error.Message}")));
        }
        var commands = schemas.ToDictionary(
            entry => entry.Name,
            entry =>
            {
                var fields = CanonicalSceneJson.ToNode(CommandFormSchemas.Fields(entry.FieldSchema!))!.AsArray();
                GeneratedSceneMemberNames.Fields(fields, entry.Names);
                return new Command(entry.Schema!, fields, entry.Names, entry.Creates);
            },
            StringComparer.Ordinal);

        StripSampleData(document);
        EnrichColumns(document, context);
        GeneratedScreenDataFilters.Apply(document, context.Application);

        EnrichToolbarSchemas(document, context, diagnostics, commands, keys);

        if (document["screens"] is JsonArray screens)
        {
            foreach (var screen in screens.OfType<JsonObject>())
            {
                Apply(screen, commands);
            }
        }

        foreach (var warning in diagnostics.All.Where(diagnostic => diagnostic.Code == CommandReferences.UnusableChoiceCode))
        {
            warnings?.Add(new(warning.Code, ArtifactRenderDiagnosticSeverity.Warning, warning.Message, context.Application.Id));
        }

        document["responseContracts"] = new CommandResponseContracts(context.Application, numericEnumerations: true).From(
            document,
            name => JsonNamingPolicy.CamelCase.ConvertName(GeneratedPascalCase.From(name)),
            context.MemberNames.WireProperty,
            command => keys.GetValueOrDefault(command.Id, command.Name));
        ResponseMemberNames.Apply(document, name => JsonNamingPolicy.CamelCase.ConvertName(GeneratedPascalCase.From(name)));
        GeneratedSceneMemberNames.Arguments(document, commands.ToDictionary(pair => pair.Key, pair => pair.Value.Names, StringComparer.Ordinal));
        return CanonicalSceneJson.Write(document);
    }

    // Toolbar dialogs use the runtime command schemas. Leave documents without a toolbar command schema unchanged.
    static void EnrichToolbarSchemas(JsonObject document, SemanticApplicationContext context, global::Cratis.Scene.Screenplay.ConversionDiagnostics diagnostics, IReadOnlyDictionary<string, Command> commands, IReadOnlyDictionary<SemanticId, string> keys)
    {
        var toolbarActions = ToolbarChoiceSchemas.ItemActions(document).ToArray();
        if (!CanonicalSceneJson.NamesSlices(document) && toolbarActions.Length == 0) return;

        var runtimeSchemas = commands.ToDictionary(command => command.Key, command => command.Value.Schema, StringComparer.Ordinal);
        var modeled = context.Commands.Values.ToLookup(command => keys[command.Id], StringComparer.Ordinal);
        foreach (var (action, command) in toolbarActions)
        {
            if (modeled[command].FirstOrDefault() is not { } model) continue;

            if (ToolbarChoiceSchemas.For(context.Application, command, action["choices"], model.Properties, diagnostics, context.MemberNames.WireProperty) is { } choice)
            {
                runtimeSchemas[choice.Key] = choice.Value;
            }

            RenameToolbarParameters(action, model.Properties, context);
        }

        document["commandSchemas"] = new JsonObject(runtimeSchemas.OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new KeyValuePair<string, JsonNode?>(entry.Key, JsonValue.Create(entry.Value))));
    }

    static void RenameToolbarParameters(JsonObject action, IEnumerable<SemanticProperty> properties, SemanticApplicationContext context)
    {
        if (action["parameters"] is not JsonArray parameters) return;

        var inputs = properties.ToDictionary(property => property.Name, StringComparer.Ordinal);
        foreach (var parameter in parameters.OfType<JsonObject>())
        {
            if (parameter["name"]?.GetValue<string>() is { } name && inputs.TryGetValue(name, out var input))
            {
                parameter["name"] = context.MemberNames.WireProperty(input);
            }
        }
    }

    static void EnrichColumns(JsonNode? node, SemanticApplicationContext context, IReadOnlySet<string>? screenQueries = null)
    {
        if (node is JsonArray array)
        {
            foreach (var child in array)
            {
                EnrichColumns(child, context, screenQueries);
            }
        }
        else if (node is JsonObject element)
        {
            if (element["slotContent"] is not null && Text(element, "name") is not null)
            {
                screenQueries = QueryNames(element);
            }
            if (Text(element, "componentName") == "core:table" && element["properties"] is JsonObject properties)
            {
                var target = Text(properties, "typeName") ?? Text(properties, "target");
                var readModel = context.ReadModels.Values.FirstOrDefault(model => target == model.Name || target?.EndsWith($".{model.Name}", StringComparison.Ordinal) == true);
                if (readModel is not null && element["slots"]?["columns"] is JsonArray columns)
                {
                    var tone = ToneQuery(context, readModel, screenQueries)?.Tones;
                    if (tone is not null)
                    {
                        properties["toneField"] = ToneWire(tone.ToneField);
                        ApplyTones(columns, tone);
                    }

                    foreach (var column in columns.OfType<JsonObject>())
                    {
                        if (column["properties"] is not JsonObject columnProperties) continue;
                        var property = readModel.Properties.FirstOrDefault(property => Text(columnProperties, "property") == property.Name || Text(columnProperties, "property") == context.MemberNames.WireProperty(property));
                        if (property?.Type is { IsCollection: false, Kind: SemanticTypeReferenceKind.Concept } type && context.Concepts.TryGetValue(type.Target, out var concept) && !concept.Values.IsEmpty)
                        {
                            columnProperties["options"] = new JsonArray([.. concept.Values.Select(value => JsonValue.Create(value))]);

                            // Explicit numbers are the identity of a member; without them the options' positions are.
                            if (concept.Numbers is { } numbers)
                            {
                                columnProperties["optionValues"] = new JsonArray([.. numbers.Select(number => JsonValue.Create(number))]);
                            }
                        }
                    }
                }
            }

            foreach (var (_, child) in element)
            {
                EnrichColumns(child, context, screenQueries);
            }
        }
    }

    static string ToneWire(string name) => JsonNamingPolicy.CamelCase.ConvertName(Identifiers.ToPascalCase(name));

    static HashSet<string> QueryNames(JsonNode? node)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        Collect(node);
        return names;

        void Collect(JsonNode? current)
        {
            if (current is JsonArray array)
            {
                foreach (var child in array) Collect(child);
            }
            else if (current is JsonObject element)
            {
                if (Text(element, "componentName") == "core:data" && element["properties"] is JsonObject data && Text(data, "query") is { } query)
                {
                    names.Add(query);
                }

                foreach (var (_, child) in element) Collect(child);
            }
        }
    }

    // The table's query is the one its screen binds with a core:data; failing that, the only tone-bearing query over the read model. Ambiguous means no tones.
    static SemanticKeyedQuery? ToneQuery(SemanticApplicationContext context, SemanticReadModel readModel, IReadOnlySet<string>? screenQueries)
    {
        var candidates = context.Queries.Values.Where(query => query.ReadModel == readModel.Id && query.Tones is not null).ToArray();
        var bound = candidates.Where(query => screenQueries?.Contains(query.Name) == true).ToArray();
        if (bound.Length == 1) return bound[0];
        return bound.Length == 0 && candidates.Length == 1 ? candidates[0] : null;
    }

    static void ApplyTones(JsonArray columns, SemanticQueryTone tone)
    {
        var wire = ToneWire(tone.Field);
        var outcomes = tone.Cases.Select(@case => @case.Outcome).Concat(tone.Otherwise is { } otherwise ? [otherwise] : []);
        foreach (var column in columns.OfType<JsonObject>())
        {
            if (column["properties"] is not JsonObject columnProperties || (Text(columnProperties, "property") != wire && Text(columnProperties, "property") != tone.Field)) continue;
            columnProperties["kind"] = "status";
            var tones = new JsonObject();
            foreach (var outcome in outcomes)
            {
                tones[outcome.Label] = outcome.Tone;
            }

            columnProperties["tones"] = tones;
        }
    }

    // Sample data exists to preview with at design time; the runtime document a production application ships carries none (spec SD6).
    static void StripSampleData(JsonObject document)
    {
        document.Remove("sampleDataPacks");
        document.Remove("blueprintSampleDataPacks");
        foreach (var profile in (document["uiProfiles"] as JsonArray ?? []).OfType<JsonObject>())
        {
            profile.Remove("sampleData");
        }
    }

    static void Apply(JsonObject screen, IReadOnlyDictionary<string, Command> commands)
    {
        var forms = (screen["forms"] as JsonArray ?? []).OfType<JsonObject>().Select(form => Enrich(form, commands)).ToArray();
        var formsByCommand = forms
            .Where(form => Text(form, "forCommand") is not null)
            .GroupBy(form => Text(form, "forCommand")!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        var slotContent = screen["slotContent"] as JsonObject ?? [];
        foreach (var (_, slot) in slotContent)
        {
            EnrichAll(slot, commands, formsByCommand);
        }

        foreach (var contribution in (screen["contributions"] as JsonArray ?? []).OfType<JsonObject>())
        {
            EnrichAll(contribution["content"], commands, formsByCommand);
        }

        if (forms.Length > 0)
        {
            var slot = slotContent[FormsSlot] as JsonArray ?? [];
            foreach (var form in forms)
            {
                slot.Add(FormElement(Text(screen, "name") ?? string.Empty, form, commands));
            }

            slotContent[FormsSlot] = slot;
            screen["slotContent"] = slotContent;
        }

        screen["forms"] = new JsonArray();
    }

    static JsonObject Enrich(JsonObject form, IReadOnlyDictionary<string, Command> commands)
    {
        var enriched = form.DeepClone().AsObject();
        if (Text(enriched, "forCommand") is { } name && commands.TryGetValue(name, out var command))
        {
            if (Count(enriched["fields"]) == 0)
            {
                enriched["fields"] = command.Fields.DeepClone();
            }
            else
            {
                GeneratedSceneMemberNames.Fields(enriched["fields"], command.Names);
            }
            GeneratedSceneMemberNames.Fields(enriched["layout"], command.Names);
        }

        return enriched;
    }

    static void EnrichAll(JsonNode? node, IReadOnlyDictionary<string, Command> commands, IReadOnlyDictionary<string, JsonObject> formsByCommand)
    {
        switch (node)
        {
            case JsonArray elements:
                foreach (var element in elements)
                {
                    EnrichAll(element, commands, formsByCommand);
                }

                break;

            case JsonObject element:
                foreach (var (_, slot) in element["slots"] as JsonObject ?? [])
                {
                    EnrichAll(slot, commands, formsByCommand);
                }

                if (Text(element, "componentName") == "core:action" && element["properties"] is JsonObject properties && Text(properties, "command") is { } name)
                {
                    var form = formsByCommand.GetValueOrDefault(name);
                    ApplyCommandMetadata(properties, name, commands.GetValueOrDefault(name), form?["fields"]);
                    if (form is not null)
                    {
                        properties["form"] = form["name"]?.DeepClone();
                        properties["onSubmit"] = form["onSubmit"]?.DeepClone();
                        properties["generationMode"] = form["generationMode"]?.DeepClone();
                        properties["layout"] = form["layout"]?.DeepClone();
                        if (form["populateSource"] is { } populateSource)
                        {
                            properties["populateSource"] = populateSource.DeepClone();
                        }
                    }
                }

                break;
        }
    }

    static JsonObject FormElement(string screen, JsonObject form, IReadOnlyDictionary<string, Command> commands)
    {
        var command = Text(form, "forCommand") ?? string.Empty;
        var element = CanonicalSceneJson.ToNode(new SceneElements.ExternalComponent
        {
            Id = $"form-{screen}-{Text(form, "name")}",
            Name = Text(form, "name") ?? string.Empty,
            ComponentName = CommandFormComponent,
            Properties = new Dictionary<string, object?>(StringComparer.Ordinal),
            Slots = new Dictionary<string, IReadOnlyList<SceneElements.SceneElement>>(StringComparer.Ordinal)
        })!.AsObject();

        var properties = new JsonObject
        {
            ["command"] = command,
            ["label"] = form["name"]?.DeepClone(),
            ["generationMode"] = form["generationMode"]?.DeepClone(),
            ["layout"] = form["layout"]?.DeepClone(),
            ["fields"] = form["fields"]?.DeepClone() ?? new JsonArray(),
            ["onSubmit"] = form["onSubmit"]?.DeepClone() ?? new JsonArray()
        };
        ApplyCommandMetadata(properties, command, commands.GetValueOrDefault(command), form["fields"]);
        element["properties"] = properties;
        return element;
    }

    static void ApplyCommandMetadata(JsonObject properties, string name, Command? command, JsonNode? formFields)
    {
        if (command is null)
        {
            properties["metadataStatus"] = "missing";
            properties["metadataError"] = $"Command metadata for '{name}' is missing; Stage will not submit an empty payload.";
            properties.Remove("schema");
            properties.Remove("parameterless");
            properties.Remove("createsEntity");
            if (Count(formFields) == 0)
            {
                properties.Remove("fields");
            }

            return;
        }

        properties["schema"] = command.Schema;
        properties["fields"] = Count(formFields) > 0 ? formFields!.DeepClone() : command.Fields.DeepClone();
        properties["parameterless"] = command.Fields.Count == 0;
        properties["createsEntity"] = command.Creates;
        properties["metadataStatus"] = "available";
        properties.Remove("metadataError");
    }

    static int Count(JsonNode? node) => node is JsonArray array ? array.Count : 0;

    static string? Text(JsonObject node, string name) =>
        node[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    sealed record Command(string Schema, JsonArray Fields, IReadOnlyDictionary<string, string> Names, bool Creates);
}
