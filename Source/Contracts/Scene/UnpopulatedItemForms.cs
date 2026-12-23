// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Screenplay;

namespace Cratis.Stage.Contracts.Scene;

[SuppressMessage("Design", "MA0182", Justification = "Used by the host and Cratis renderer through InternalsVisibleTo.")]
internal static class UnpopulatedItemForms
{
    internal const string DiagnosticCode = "STAGE-SCENE-FORM-001";
    internal const string MissingInputDiagnosticCode = "STAGE-SCENE-FORM-005";

    static readonly JsonElement _emptyArray = JsonSerializer.SerializeToElement(System.Array.Empty<object>());

    internal static IEnumerable<string> In(
        JsonElement scene,
        IEnumerable<SemanticReadModel> readModels,
        IEnumerable<SemanticKeyedQuery> queries,
        Func<SemanticProperty, string> memberName)
    {
        foreach (var screen in Array(Member(scene, "screens")))
        {
            var components = ScreenComponents(screen).ToArray();
            var table = ItemTable(components);
            if (table is null) continue;
            var row = RowType(Member(table.Value, "properties"), readModels, queries);
            if (row is null) continue;
            var members = row.Properties.Select(memberName).ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var action in components.Where(component => Text(component, "componentName") == "core:action"))
            {
                if (WarningFor(Member(action, "properties"), members) is { } warning) yield return warning;
            }
        }
    }

    internal static IEnumerable<string> MissingInputsIn(
        JsonElement scene,
        IEnumerable<SemanticCommand> commands,
        IReadOnlyDictionary<SemanticId, string> keys,
        Func<SemanticProperty, string> memberName)
    {
        var commandsByKey = commands.ToLookup(command => keys[command.Id], StringComparer.Ordinal);
        return Array(Member(scene, "screens")).SelectMany(screen => WarningsForScreen(screen, commandsByKey, memberName));
    }

    static IEnumerable<string> WarningsForScreen(
        JsonElement screen,
        ILookup<string, SemanticCommand> commands,
        Func<SemanticProperty, string> memberName)
    {
        var actions = ScreenComponents(screen).Where(component => Text(component, "componentName") == "core:action")
            .Select(component => Member(component, "properties"))
            .Where(action => Text(action, "actionSubject") == "item" && Text(action, "metadataStatus") == "available");

        foreach (var action in actions)
        {
            if (Text(action, "form") is not { } form || Text(action, "command") is not { } name) continue;
            var key = Text(action, "commandKey") ?? name;
            if (commands[key].Take(2).ToArray() is not [var command] || CanPopulate(screen, action, form)) continue;

            foreach (var input in MissingInputs(action, command, memberName))
            {
                yield return $"Form '{form}' for item action '{name}' does not supply required input '{input}'. Add 'with {input} from item.<field>' or a form field.";
            }
        }
    }

    static IEnumerable<string> MissingInputs(JsonElement action, SemanticCommand command, Func<SemanticProperty, string> memberName)
    {
        if (Text(action, "schema") is not { } schemaText || ParseSchema(schemaText) is not { } schema) yield break;
        using (schema)
        {
            var properties = Member(schema.RootElement, "properties");
            var required = Array(Member(schema.RootElement, "required")).Where(value => value.ValueKind == JsonValueKind.String)
                .Select(value => value.GetString()).OfType<string>().ToHashSet(StringComparer.Ordinal);

            // The runtime can generate fields for a form without its own. Diagnose only a known, non-empty field list.
            var fields = Array(Member(action, "fields")).Select(field => Text(field, "sourceProperty") ?? Text(field, "name")).ToArray();
            if (fields.Length == 0 || fields.Any(field => field is null)) yield break;

            foreach (var input in command.Properties.Where(input => !input.IsGenerated && !input.Type.IsOptional))
            {
                var name = memberName(input);
                var definition = Member(properties, name);
                if (!required.Contains(name) || definition.ValueKind != JsonValueKind.Object) continue;
                if (MaySupplyInput(action, fields, name, definition) || HasBinding(action, input.Name)) continue;
                yield return input.Name;
            }
        }
    }

    static bool MaySupplyInput(JsonElement action, IEnumerable<string?> fields, string name, JsonElement definition) =>
        fields.Any(field => field == name || field?.StartsWith($"{name}.", StringComparison.Ordinal) == true) ||
        HasBinding(action, name) ||

        // A picker or the identifier fill may get its value from a row, route or session we cannot know at plan/load time.
        Member(definition, SchemaSynthesizer.ReferenceKeyword).ValueKind != JsonValueKind.Undefined ||
        (Text(definition, "format") == "uuid" && Text(definition, SchemaSynthesizer.ConceptKeyword) is not null);

    static bool HasBinding(JsonElement action, string name) =>
        Member(Member(action, "subjectInputs"), name).ValueKind != JsonValueKind.Undefined ||
        Member(Member(action, "subjectValues"), name).ValueKind != JsonValueKind.Undefined ||
        Member(Member(action, "arguments"), name).ValueKind != JsonValueKind.Undefined ||
        Array(Member(action, "arguments")).Any(argument => Text(argument, "name") == name);

    // Population can supply even fields the form does not list. Do not presume what its answer contains.
    static bool CanPopulate(JsonElement screen, JsonElement action, string form) =>
        IsPopulateSource(Member(action, "populateSource")) || Array(Member(screen, "forms")).Any(candidate =>
            Text(candidate, "name") == form && IsPopulateSource(Member(candidate, "populateSource")));

    static bool IsPopulateSource(JsonElement source) => HasPopulateSource(source) || Text(Member(source, "itemBinding"), "path") is { Length: 0 };

    static JsonDocument? ParseSchema(string schema)
    {
        try
        {
            return JsonDocument.Parse(schema);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    static IEnumerable<JsonElement> ScreenComponents(JsonElement screen) => SlotElements(Member(screen, "slotContent"))
        .Concat(Array(Member(screen, "contributions")).Select(contribution => Member(contribution, "content")))
        .SelectMany(Components);

    // Item actions do not name their row source. Diagnose only when the screen has one known table row type.
    static JsonElement? ItemTable(IEnumerable<JsonElement> components)
    {
        var sources = components.Where(component => IsItemSource(Text(component, "componentName"))).Take(2).ToArray();
        return sources is [var table] && Text(table, "componentName") == "core:table" ? table : null;
    }

    static bool IsItemSource(string? name) => name == "core:table" || name == "kanbanBoard" || name == "Cratis.Blueprint.Default:kanbanBoard";

    static string? WarningFor(JsonElement action, IReadOnlySet<string> members)
    {
        if (Text(action, "actionSubject") != "item") return null;
        var form = Text(action, "form");
        var command = Text(action, "command");
        if (form is null || command is null) return null;
        if (HasPopulateSource(Member(action, "populateSource"))) return null;
        return HasMatchingField(action, members)
            ? $"Form '{form}' for item action '{command}' has fields matching the item but no populate source. Add 'populate from item' to prefill the form."
            : null;
    }

    static bool HasPopulateSource(JsonElement source) => Text(source, "queryName") is { Length: > 0 } || Text(Member(source, "itemBinding"), "path") is { Length: > 0 };

    static bool HasMatchingField(JsonElement action, IReadOnlySet<string> members)
    {
        var bound = Member(action, "subjectInputs");
        return Array(Member(action, "fields")).Select(field => Text(field, "sourceProperty") ?? Text(field, "name")).OfType<string>()
            .Any(name => members.Contains(name) && Member(bound, name).ValueKind == JsonValueKind.Undefined);
    }

    static SemanticReadModel? RowType(JsonElement properties, IEnumerable<SemanticReadModel> readModels, IEnumerable<SemanticKeyedQuery> queries)
    {
        var target = Text(properties, "typeName") ?? Text(properties, "target");
        var query = Text(properties, "query");
        var targetParts = target?.Split(" as ", 2, StringSplitOptions.TrimEntries);
        query ??= targetParts is [_, var alias] ? alias : null;
        var type = targetParts?[0].Split('.')[^1];

        var queryTypes = queries.Where(candidate => candidate.Name == query).Select(candidate => candidate.ReadModel).Distinct().Take(2).ToArray();
        var matches = queryTypes switch
        {
            [var readModel] => readModels.Where(model => model.Id == readModel),
            [] => readModels.Where(model => model.Name == type),
            _ => []
        };
        return matches.Take(2).ToArray() is [var row] ? row : null;
    }

    static IEnumerable<JsonElement> Components(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object || Text(element, "componentName") == "core:slot") yield break;
        yield return element;
        foreach (var child in SlotElements(Member(element, "slots")).SelectMany(Components)) yield return child;
    }

    static IEnumerable<JsonElement> SlotElements(JsonElement slots) => slots.ValueKind == JsonValueKind.Object
        ? slots.EnumerateObject().SelectMany(slot => Array(slot.Value))
        : [];

    static JsonElement.ArrayEnumerator Array(JsonElement value) => (value.ValueKind == JsonValueKind.Array ? value : _emptyArray).EnumerateArray();

    static JsonElement Member(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    static string? Text(JsonElement element, string name) => Member(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
}
