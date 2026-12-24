// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Finds specification values that are absent although the origin's contract requires them. The consumer may declare
/// such a property optional, but the origin's type cannot hold the absence.
/// </summary>
internal static class SemanticImportedFixtureValues
{
    /// <summary>Finds the first absent value that the origin requires.</summary>
    /// <param name="context">The consumer application with its matched imports.</param>
    /// <param name="contract">The consumer's event declaration.</param>
    /// <param name="values">The authored event values.</param>
    /// <returns>The property path, or null when the origin's types can hold every value.</returns>
    internal static string? AbsentAtOrigin(SemanticApplicationContext context, SemanticId contract, ImmutableArray<SemanticPropertyValue> values) =>
        Absent(context, context.Events[contract].Properties, context.ImportedEvents.GetValueOrDefault(contract)?.Properties ?? [], values, string.Empty);

    static string? Absent(
        SemanticApplicationContext context,
        ImmutableArray<SemanticProperty> properties,
        ImmutableArray<OriginContractProperty> origin,
        ImmutableArray<SemanticPropertyValue> values,
        string parent)
    {
        foreach (var property in properties)
        {
            var path = $"{parent}{property.Name}";
            var value = values.SingleOrDefault(candidate => candidate.TargetProperty == property.Id)?.Value;
            if (value is null or SemanticNullValue)
            {
                if (origin.Any(candidate => candidate.Name == property.Name && !candidate.Optional)) return path;
                continue;
            }
            if (AbsentInside(context, property.Type, value, path) is { } nested) return nested;
        }
        return null;
    }

    static string? AbsentInside(SemanticApplicationContext context, SemanticTypeReference type, SemanticValue value, string path) => value switch
    {
        SemanticArrayValue array => array.Values.Select(item => AbsentInside(context, type, item, $"{path}[]")).FirstOrDefault(found => found is not null),
        SemanticCompositeValue composite when type.Kind == SemanticTypeReferenceKind.CompositeType =>
            Absent(context, context.Types[type.Target].Properties, context.ImportedSharedTypes.GetValueOrDefault(type.Target)?.Properties ?? [], composite.Properties, $"{path}."),
        _ => null
    };
}
