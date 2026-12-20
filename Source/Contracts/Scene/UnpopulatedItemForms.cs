// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Scene;

[SuppressMessage("Design", "MA0182", Justification = "Used by the host and Cratis renderer through InternalsVisibleTo.")]
internal static class UnpopulatedItemForms
{
    internal const string DiagnosticCode = "STAGE-SCENE-FORM-001";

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
