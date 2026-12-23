// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Bridges the origin's CLR payload and the consumer's modeled values at the event boundary.</summary>
internal static class SemanticImportedEventRendering
{
    internal static string Read(OriginContractEvent origin, SemanticProperty property, SemanticTypeSystem types, string member)
    {
        var source = origin.Properties.Single(candidate => candidate.Name == property.Name);
        var target = property.Type;
        var primitive = Unwrap(source, types, member);
        var expression = target.Kind == SemanticTypeReferenceKind.Concept
            ? $"new {types.Type(target with { IsOptional = false })}({primitive})"
            : primitive;
        return source.Optional && expression != member ? $"({member} is null ? ({types.Type(target)})null : {expression})" : expression;
    }

    internal static string Fact(
        OriginContractEvent origin,
        SemanticEventContract contract,
        ImmutableArray<SemanticPropertyValue> values,
        SemanticTypeSystem types)
    {
        var arguments = origin.Properties.Select(property =>
        {
            var local = contract.Properties.SingleOrDefault(candidate => candidate.Name == property.Name);
            var value = local is null ? null : values.SingleOrDefault(candidate => candidate.TargetProperty == local.Id)?.Value;
            return $"{Identifiers.ToPascalCase(property.Name)}: {Argument(property, value, types)}";
        });
        return $"new global::{origin.Type}({string.Join(", ", arguments)})";
    }

    static string Unwrap(OriginContractProperty source, SemanticTypeSystem types, string member)
    {
        var primitive = source switch
        {
            { Kind: "concept" } => $"{member}.Value",
            { Optional: true, Primitive: not nameof(SemanticPrimitiveType.Text) } => $"{member}.GetValueOrDefault()",
            _ => member
        };
        return source.Primitive == nameof(SemanticPrimitiveType.WholeNumber)
            ? $"checked(({types.Primitive(SemanticPrimitiveType.WholeNumber)}){primitive})"
            : primitive;
    }

    static string Argument(OriginContractProperty property, SemanticValue? value, SemanticTypeSystem types)
    {
        if (value is null)
        {
            return "default!";
        }
        if (value is SemanticNullValue)
        {
            return property.Optional ? "null" : "default!";
        }

        var primitive = Enum.Parse<SemanticPrimitiveType>(property.Primitive!);

        // Unsuffixed integer constants bind to the origin's constructor, whether its ESM renders Int32 or Int64.
        var argument = primitive == SemanticPrimitiveType.WholeNumber && value is SemanticNumberValue whole
            ? decimal.ToInt64(whole.Value).ToString(CultureInfo.InvariantCulture)
            : types.Value(value, SemanticTypeReference.ForPrimitive(primitive));
        return property.Kind == "concept" ? $"new global::{property.Type}({argument})" : argument;
    }
}
