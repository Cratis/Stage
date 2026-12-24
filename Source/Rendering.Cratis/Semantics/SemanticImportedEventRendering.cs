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
        var expression = source.Kind == "collection"
            ? ReadCollection(source.AsElement(), target with { IsCollection = false, IsOptional = false }, types, member)
            : ReadScalar(source, target, types, member);
        return source.Optional && expression != member ? $"({member} is null ? ({types.Type(target)})null : {expression})" : expression;
    }

    internal static string Fact(
        OriginContractEvent origin,
        SemanticEventContract contract,
        ImmutableArray<SemanticPropertyValue> values,
        SemanticTypeSystem types,
        SemanticApplicationContext context) =>
        Construct(origin.Type, origin.Properties, contract.Properties, values, types, context);

    internal static string Composite(
        OriginContractDefinition origin,
        SemanticCompositeType local,
        SemanticCompositeValue value,
        SemanticTypeSystem types,
        SemanticApplicationContext context) =>
        Construct(origin.Type, origin.Properties, local.Properties, value.Properties, types, context);

    static string ReadCollection(OriginContractProperty element, SemanticTypeReference target, SemanticTypeSystem types, string member)
    {
        const string parameter = "item";
        var expression = ReadScalar(element, target, types, parameter);
        return expression == parameter ? member : $"global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Select({member}, {parameter} => {expression}))";
    }

    static string ReadScalar(OriginContractProperty source, SemanticTypeReference target, SemanticTypeSystem types, string member)
    {
        if (string.Equals(source.Kind, "enum", StringComparison.Ordinal) || string.Equals(source.Kind, "composite", StringComparison.Ordinal)) return member;
        var primitive = Unwrap(source, types, member);
        return target.Kind == SemanticTypeReferenceKind.Concept
            ? $"new {types.Type(target with { IsOptional = false })}({primitive})"
            : primitive;
    }

    static string Construct(
        string type,
        ImmutableArray<OriginContractProperty> origin,
        ImmutableArray<SemanticProperty> properties,
        ImmutableArray<SemanticPropertyValue> values,
        SemanticTypeSystem types,
        SemanticApplicationContext context)
    {
        var arguments = origin.Select(property =>
        {
            var local = properties.SingleOrDefault(candidate => candidate.Name == property.Name);
            var value = local is null ? null : values.SingleOrDefault(candidate => candidate.TargetProperty == local.Id)?.Value;
            return $"{Identifiers.ToPascalCase(property.Name)}: {Argument(property, value, local?.Type.Target, types, context)}";
        });
        return $"new global::{type}({string.Join(", ", arguments)})";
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

    static string Argument(OriginContractProperty property, SemanticValue? value, SemanticId? target, SemanticTypeSystem types, SemanticApplicationContext context)
    {
        if (value is null)
        {
            return "default!";
        }
        if (value is SemanticNullValue)
        {
            return property.Optional ? "null" : "default!";
        }

        if (property.Kind == "collection" && value is SemanticArrayValue array)
        {
            var element = property.AsElement();
            return $"[{string.Join(", ", array.Values.Select(item => Argument(element, item, target, types, context)))}]";
        }
        if (property.Kind == "enum" && value is SemanticTextValue text)
        {
            return $"global::{property.Type}.{Identifiers.ToPascalCase(text.Value)}";
        }
        if (property.Kind == "composite" && value is SemanticCompositeValue composite && target is { } id)
        {
            return Composite(context.ImportedSharedTypes[id], context.Types[id], composite, types, context);
        }

        var primitive = Enum.Parse<SemanticPrimitiveType>(property.Primitive!);

        // Unsuffixed integer constants bind to the origin's constructor, whether its ESM renders Int32 or Int64.
        var argument = primitive == SemanticPrimitiveType.WholeNumber && value is SemanticNumberValue whole
            ? decimal.ToInt64(whole.Value).ToString(CultureInfo.InvariantCulture)
            : types.Value(value, SemanticTypeReference.ForPrimitive(primitive));
        return property.Kind == "concept" ? $"new global::{property.Type}({argument})" : argument;
    }
}
