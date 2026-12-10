// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Projections;

internal static class SemanticProjectionTemplates
{
    internal static bool ReadsActor(SemanticProjectionScope scope) =>
        scope.From.SelectMany(from => from.Mappings).Concat(scope.Joins.SelectMany(join => join.Mappings))
            .Any(mapping => mapping.Source is SemanticProjectionTemplate template && template.Parts.Any(part => part.Value is SemanticProjectionEventContextValue value && Actor(value.Path) is not null)) ||
        scope.Children.Any(child => ReadsActor(child.Scope)) || scope.Nested.Any(nested => ReadsActor(nested.Scope));

    internal static string? Refusal(SemanticProjectionMapping mapping, SemanticProperty target, SemanticEventContract @event, SemanticApplicationContext context)
    {
        if (mapping.Factor is not null || mapping.Operation is not (SemanticProjectionOperation.Set or SemanticProjectionOperation.SetOnce) ||
            target.Type.IsCollection || Primitive(target.Type, context) != SemanticPrimitiveType.Text)
        {
            return "a projection template requires Set or SetOnce on a scalar text target";
        }

        return TryBuild((SemanticProjectionTemplate)mapping.Source!, @event, context, static name => name, out _);
    }

    internal static string Build(SemanticProjectionTemplate template, SemanticEventContract @event, SemanticApplicationContext context, Func<string, string> memberName) =>
        TryBuild(template, @event, context, memberName, out var expression) is { } refusal
            ? throw new InvalidOperationException(refusal)
            : expression;

    static string? TryBuild(SemanticProjectionTemplate template, SemanticEventContract @event, SemanticApplicationContext context, Func<string, string> memberName, out string expression)
    {
        expression = string.Empty;
        var builder = new StringBuilder();
        foreach (var part in template.Parts)
        {
            if (part is { Text: { } text, Value: null } && !text.Contains('`') && !text.Contains("${", StringComparison.Ordinal))
            {
                builder.Append(text);
            }
            else if (part.Text is null && Hole(part.Value, @event, context, memberName) is { } hole)
            {
                builder.Append("${").Append(hole).Append('}');
            }
            else
            {
                var detail = part.Value is SemanticProjectionEventContextValue value ? $"context member '{value.Path}'" : "the part";
                return $"projection template {detail} has no portable Chronicle expression";
            }
        }
        expression = builder.ToString();
        return null;
    }

    static string? Hole(SemanticProjectionValue? value, SemanticEventContract @event, SemanticApplicationContext context, Func<string, string> memberName) => value switch
    {
        SemanticProjectionEventSourceIdentity or SemanticProjectionEventContextValue { Path: "eventSourceId" } => "$eventSourceId",
        SemanticProjectionEventContextValue path => Actor(path.Path),
        SemanticProjectionEventProperty property => EventPath(property.Path, @event.Properties, context, memberName),
        _ => null
    };

    // Screenplay 7.12 excludes date-time template holes, including occurred, rather than promising a portable format.
    static string? Actor(string path) => path switch
    {
        "causedBy.subject" => "$causedBy(subject)",
        "causedBy.name" => "$causedBy(name)",
        "causedBy.userName" => "$causedBy(userName)",
        _ => null
    };

    static string? EventPath(ImmutableArray<SemanticId> path, IReadOnlyList<SemanticProperty> properties, SemanticApplicationContext context, Func<string, string> memberName)
    {
        var names = new List<string>();
        for (var index = 0; index < path.Length; index++)
        {
            var property = properties.SingleOrDefault(candidate => candidate.Id == path[index]);
            if (property?.Type is not { IsCollection: false } || !ChronicleEventPropertyNameIsSafe.Check(property.Name)) return null;
            names.Add(memberName(property.Name));
            if (index == path.Length - 1)
            {
                return Primitive(property.Type, context) is SemanticPrimitiveType.Uuid or SemanticPrimitiveType.Text or SemanticPrimitiveType.WholeNumber or
                    SemanticPrimitiveType.DecimalNumber or SemanticPrimitiveType.Boolean ? string.Join('.', names) : null;
            }
            if (property.Type.IsOptional || property.Type.Kind != SemanticTypeReferenceKind.CompositeType ||
                !context.Types.TryGetValue(property.Type.Target, out var composite))
            {
                return null;
            }
            properties = composite.Properties;
        }
        return null;
    }

    static SemanticPrimitiveType Primitive(SemanticTypeReference type, SemanticApplicationContext context) => type.Kind switch
    {
        SemanticTypeReferenceKind.Primitive => type.Primitive,
        SemanticTypeReferenceKind.Concept when context.Concepts.TryGetValue(type.Target, out var concept) && concept.Values.IsEmpty => concept.Primitive,
        _ => SemanticPrimitiveType.Unknown
    };
}
