// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Specifications;

/// <summary>
/// Explains why a supplied property value does not fit its declared type, the way the Screenplay evaluator does (Screenplay 7.9.0).
/// </summary>
internal static class SemanticRunPropertyMismatch
{
    const int MaximumPreviewLength = 40;
    const int MaximumEnumValues = 5;

    static readonly Dictionary<SemanticPrimitiveType, string> _examples = new()
    {
        [SemanticPrimitiveType.Uuid] = "9b49547a-611e-4772-9725-003d3690af9c",
        [SemanticPrimitiveType.Text] = "'hello'",
        [SemanticPrimitiveType.WholeNumber] = "42",
        [SemanticPrimitiveType.DecimalNumber] = "12.5",
        [SemanticPrimitiveType.Boolean] = "true",
        [SemanticPrimitiveType.Date] = "2026-12-31",
        [SemanticPrimitiveType.DateTime] = "2026-12-31T00:00:00.0000000Z"
    };

    // Never reveal a value of a personal or secret concept.
    internal static InvalidSemanticContract Create(string description, SemanticValue value, SemanticPrimitiveType primitive, SemanticConcept? concept)
    {
        var primitiveName = PrimitiveName(primitive);
        var type = concept is null ? primitiveName : $"{concept.Name} ({primitiveName})";
        if (primitive == SemanticPrimitiveType.DateTime) type += " with seven fractional digits and an explicit offset or Z";
        var guidance = concept is null ? Example(primitive) : ConceptGuidance(concept, primitive);
        var received = concept?.Compliance is { Personal: not null } or { Secret: not null } ? "a withheld value" : Preview(value);

        return new($"{char.ToUpperInvariant(description[0])}{description[1..]} expects {type}{guidance}; received {received}.");
    }

    static string PrimitiveName(SemanticPrimitiveType primitive) => primitive switch
    {
        SemanticPrimitiveType.Text => "String",
        SemanticPrimitiveType.WholeNumber => "Int",
        SemanticPrimitiveType.DecimalNumber => "Decimal",
        SemanticPrimitiveType.Boolean => "Bool",
        _ => primitive.ToString()
    };

    static string ConceptGuidance(SemanticConcept concept, SemanticPrimitiveType primitive)
    {
        if (!concept.Values.IsEmpty) return AllowedValues(concept);
        return concept.Validations.IsEmpty ? Example(primitive) : string.Empty;
    }

    static string AllowedValues(SemanticConcept concept)
    {
        var values = string.Join(", ", concept.Values.Take(MaximumEnumValues).Select(value => $"'{value}'"));
        return $" (allowed values: {values}{(concept.Values.Length > MaximumEnumValues ? ", …" : string.Empty)})";
    }

    static string Example(SemanticPrimitiveType primitive) => _examples.TryGetValue(primitive, out var example) ? $" (for example {example})" : string.Empty;

    static string Preview(SemanticValue value) => value switch
    {
        SemanticNullValue or SemanticTextValue { Value.Length: 0 } => "an empty value",
        SemanticTextValue text => $"'{BoundedText(text.Value)}'",
        SemanticNumberValue number => number.Value.ToString(CultureInfo.InvariantCulture),
        SemanticBooleanValue boolean => boolean.Value ? "true" : "false",
        SemanticArrayValue => "a collection",
        _ => "a composite value"
    };

    static string BoundedText(string value)
    {
        var preview = new StringBuilder(MaximumPreviewLength + 1);
        foreach (var rune in value.EnumerateRunes())
        {
            var display = rune.Value switch
            {
                '\\' => "\\\\",
                '\'' => "\\'",
                _ when Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator =>
                    $"\\u{{{rune.Value.ToString("X", CultureInfo.InvariantCulture)}}}",
                _ => rune.ToString()
            };
            if (preview.Length + display.Length > MaximumPreviewLength) return preview.Append('…').ToString();
            preview.Append(display);
        }

        return preview.ToString();
    }
}
