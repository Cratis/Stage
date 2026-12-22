// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Contracts.Execution;

internal static class BodyComputeWire
{
    static readonly ImmutableArray<string> _failureOutcomes = ["refused", "faulted", "exceeded-time", "exceeded-memory"];

    internal static bool Valid(BodyEvaluation evaluation, BodyComputeShape? shape) => evaluation.Outcome == "computed"
        ? Read(evaluation, shape) is not null
        : evaluation is { Compute: null, Value: null, Messages.IsEmpty: true } && _failureOutcomes.Contains(evaluation.Outcome, StringComparer.Ordinal);

    internal static SemanticComputeBodyResult? Read(BodyEvaluation evaluation, BodyComputeShape? shape)
    {
        if (shape is not { Concepts: not null, Composites: not null } || evaluation.Outcome != "computed" ||
            evaluation is not { Value: null, Diagnostic: null, Messages.IsEmpty: true, Compute: { } reply } ||
            shape.Returns.IsDefault || shape.Outlets.IsDefaultOrEmpty || reply.Returned.IsDefault ||
            reply.Returned.Length != shape.Returns.Length || !shape.Outlets.Contains(reply.Outlet, StringComparer.Ordinal))
        {
            return null;
        }

        var values = ImmutableArray.CreateBuilder<SemanticAbilityFieldValue>(reply.Returned.Length);
        try
        {
            for (var index = 0; index < reply.Returned.Length; index++)
            {
                var field = ReadField(reply.Returned[index], shape.Returns[index], shape);
                if (field is null) return null;
                values.Add(field);
            }
            return SemanticComputeBodyResult.Computed(reply.Outlet, values.MoveToImmutable());
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or FormatException or OverflowException)
        {
            return null;
        }
    }

    static SemanticAbilityFieldValue? ReadField(BodyComputeValue? field, BodyComputeReturn? declared, BodyComputeShape shape)
    {
        if (field is null || declared is null || field.Name != declared.Name) return null;
        var value = SemanticValueWire.Read(field.Value);
        return Matches(value, declared.Type, shape) ? new(field.Name, value) : null;
    }

    static bool Matches(SemanticValue value, SemanticTypeReference? type, BodyComputeShape shape)
    {
        if (type is null) return false;
        if (value is SemanticNullValue) return type.IsOptional;

        // Screenplay refuses text that is not normalized; ill-formed text throws and is refused by the caller.
        if (value is SemanticTextValue authored && !authored.Value.IsNormalized()) return false;
        if (type.IsCollection)
        {
            var element = type with { IsCollection = false, IsOptional = false };
            return value is SemanticArrayValue array && array.Values.All(item => Matches(item, element, shape));
        }

        return type.Kind switch
        {
            SemanticTypeReferenceKind.Primitive => MatchesPrimitive(value, type.Primitive, shape.UsesLongWholeNumbers),
            SemanticTypeReferenceKind.Concept => MatchesConcept(value, shape.Concepts.GetValueOrDefault(type.Target.ToString()), shape.UsesLongWholeNumbers),
            SemanticTypeReferenceKind.CompositeType => value is SemanticCompositeValue composite &&
                shape.Composites.GetValueOrDefault(type.Target.ToString()) is { } members && MatchesMembers(composite, members, shape),
            _ => false
        };
    }

    static bool MatchesConcept(SemanticValue value, BodyComputeConcept? concept, bool usesLongWholeNumbers) =>
        concept is { Values.IsDefault: false } && MatchesPrimitive(value, concept.Underlying, usesLongWholeNumbers) &&
        (concept.Values.IsEmpty || (value is SemanticTextValue text && concept.Values.Contains(text.Value, StringComparer.Ordinal)));

    static bool MatchesMembers(SemanticCompositeValue value, ImmutableDictionary<string, SemanticTypeReference> members, BodyComputeShape shape)
    {
        // SemanticValueWire already rejects duplicate ids. As in Screenplay, only optional members may be absent.
        var required = members.Values.Count(type => type is not { IsOptional: true });
        foreach (var property in value.Properties)
        {
            if (!members.TryGetValue(property.TargetProperty.ToString(), out var type) || type is null || !Matches(property.Value, type, shape)) return false;
            if (!type.IsOptional) required--;
        }
        return required == 0;
    }

    static bool MatchesPrimitive(SemanticValue value, SemanticPrimitiveType type, bool usesLongWholeNumbers) => (type, value) switch
    {
        (SemanticPrimitiveType.Text, SemanticTextValue) or (SemanticPrimitiveType.Boolean, SemanticBooleanValue) or
            (SemanticPrimitiveType.DecimalNumber, SemanticNumberValue) => true,
        (SemanticPrimitiveType.WholeNumber, SemanticNumberValue number) => decimal.Truncate(number.Value) == number.Value &&
            (usesLongWholeNumbers ? number.Value is >= long.MinValue and <= long.MaxValue : number.Value is >= int.MinValue and <= int.MaxValue),
        (SemanticPrimitiveType.Uuid, SemanticTextValue text) => Guid.TryParseExact(text.Value, "D", out var id) && id.ToString("D", CultureInfo.InvariantCulture) == text.Value,
        (SemanticPrimitiveType.Date, SemanticTextValue text) => DateOnly.TryParseExact(text.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        (SemanticPrimitiveType.DateTime, SemanticTextValue text) => DateTimeOffset.TryParseExact(text.Value, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _),
        _ => false
    };
}
