// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Numerics;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Preserves explicit fixture routes in generated seeds and event assertions.
/// </summary>
internal static class SemanticSpecificationRouteRendering
{
    internal static string Predicate(SemanticSpecificationEvent expected, SemanticApplicationContext context, string entry, SemanticTypeSystem? types = null)
    {
        if (expected.Unrouted)
        {
            return $" && {entry}.Event.Context.EventSourceType == global::Cratis.Chronicle.Events.EventSourceType.Default" +
                $" && {entry}.Event.Context.EventStreamType == global::Cratis.Chronicle.Events.EventStreamType.All" +
                $" && {entry}.Event.Context.EventStreamId == global::Cratis.Chronicle.Events.EventStreamId.Default";
        }
        if (expected.Route is not { } route) return string.Empty;
        var source = context.Application.EventSources.Single(source => source.Id == route.Source);
        var stream = source.Streams.Single(stream => stream.Id == route.Stream);

        return $" && {entry}.Event.Context.EventSourceType == {CSharpCodeBuilder.StringLiteral(source.SourceKind)}" +
            $" && {entry}.Event.Context.EventStreamType == {SemanticEventSourceArtifactRenderer.StreamReference(source, stream, context)}" +
            $" && {entry}.Event.Context.EventStreamId == {StreamId(route, context, types)}";
    }

    internal static string Arguments(SemanticFixtureRoute route, SemanticApplicationContext context, SemanticTypeSystem? types = null)
    {
        var source = context.Application.EventSources.Single(source => source.Id == route.Source);
        var stream = source.Streams.Single(stream => stream.Id == route.Stream);

        return $"eventSourceType: {CSharpCodeBuilder.StringLiteral(source.SourceKind)}, eventStreamType: {SemanticEventSourceArtifactRenderer.StreamReference(source, stream, context)}, eventStreamId: {StreamId(route, context, types)}";
    }

    internal static string ContextMembers(SemanticFixtureRoute route, SemanticApplicationContext context, SemanticTypeSystem types)
    {
        var source = context.Application.EventSources.Single(source => source.Id == route.Source);
        var stream = source.Streams.Single(stream => stream.Id == route.Stream);
        return $", EventSourceType = {CSharpCodeBuilder.StringLiteral(source.SourceKind)}, EventStreamType = {SemanticEventSourceArtifactRenderer.StreamReference(source, stream, context)}, EventStreamId = {StreamId(route, context, types)}";
    }

    internal static string Seed(SemanticFixtureRoute? route, SemanticApplicationContext context, SemanticTypeSystem? types = null) =>
        route is null ? string.Empty : $".OnStream({Arguments(route, context, types)})";

    internal static bool RoutesCommand(SemanticSpecification specification, SemanticApplicationContext context) =>
        specification.When is { } action && context.Commands[action.Command] is var command &&
        (command.Route is not null || command.Produces.Any(produced => produced.Route is not null));

    internal static IEnumerable<SemanticFixtureRoute> ForProductions(SemanticSpecification specification, SemanticApplicationContext context) =>
        specification.When is { } action
            ? context.Commands[action.Command].Produces.Where(produced => produced.Route is not null)
                .Select(produced => ForCommand(specification, context, produced)!)
            : [];

    internal static SemanticFixtureRoute? ForCommand(SemanticSpecification specification, SemanticApplicationContext context, SemanticProducedEvent? produced = null)
    {
        if (specification.When is not { } action || (produced?.Route ?? context.Commands[action.Command].Route) is not { } route) return null;
        SemanticValue value(SemanticExpression expression) => expression is SemanticValueExpression literal
            ? literal.Value
            : action.Values.Single(property => property.TargetProperty == ((SemanticResolvedExpression)expression).Target).Value;

        return new(route.Source, route.Stream)
        {
            StreamId = route.StreamId is null ? null : value(route.StreamId),
            StreamIdParts = [.. route.StreamIdParts.Select(part => new SemanticFixtureRoutePart(part.Part, value(part.Value)))]
        };
    }

    internal static bool CanFormat(SemanticFixtureRoute route, SemanticApplicationContext context)
    {
        var source = context.Application.EventSources.Single(source => source.Id == route.Source);
        var stream = source.Streams.Single(stream => stream.Id == route.Stream);

        if (stream.StreamIdType is { } type)
        {
            var key = CanonicalScalar(type, route.StreamId!, context);
            return key is not null && CanJoin(stream, key);
        }
        if (stream.StreamIdParts.IsDefaultOrEmpty) return true;
        var parts = stream.StreamIdParts.Select(part => CanonicalScalar(part.Type, route.StreamIdParts.Single(value => value.Part == part.Name).Value, context)).ToArray();
        return parts.All(part => part is not null) && CanJoin(stream, SemanticStreamIdFormatter.EncodeComposite(parts!));
    }

    static bool CanJoin(SemanticEventStream stream, string key) =>
        stream.StreamIdPrefix is not { } prefix || SemanticStreamIdFormatter.TryFormatText(prefix + key, out _, out _);

    static string StreamId(SemanticFixtureRoute route, SemanticApplicationContext context, SemanticTypeSystem? types)
    {
        var source = context.Application.EventSources.Single(source => source.Id == route.Source);
        var stream = source.Streams.Single(stream => stream.Id == route.Stream);
        var prefix = stream.StreamIdPrefix is { } text ? $"{CSharpCodeBuilder.StringLiteral(text)} + " : string.Empty;
        if (stream.StreamIdType is { } type) return prefix + Scalar(type, route.StreamId!, context, types);
        if (stream.StreamIdParts.IsDefaultOrEmpty) return "global::Cratis.Chronicle.Events.EventStreamId.Default";
        var parts = stream.StreamIdParts.Select(part => Scalar(part.Type, route.StreamIdParts.Single(value => value.Part == part.Name).Value, context, types));

        return $"{prefix}global::{context.RootNamespace}.GeneratedEventSources.StreamIds.Composite({string.Join(", ", parts)})";
    }

    static string Scalar(SemanticTypeReference type, SemanticValue value, SemanticApplicationContext context, SemanticTypeSystem? types)
    {
        var formatted = CanonicalScalar(type, value, context)!;
        if (Primitive(type, context) != SemanticPrimitiveType.Uuid) return CSharpCodeBuilder.StringLiteral(formatted);

        var expression = types?.Value(new SemanticTextValue(formatted), SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.Uuid)) ?? $"global::System.Guid.Parse({CSharpCodeBuilder.StringLiteral(formatted)})";
        return $"global::{context.RootNamespace}.GeneratedEventSources.StreamIds.Uuid({expression})";
    }

    static string? CanonicalScalar(SemanticTypeReference type, SemanticValue value, SemanticApplicationContext context) => (Primitive(type, context), value) switch
    {
        (SemanticPrimitiveType.Text, SemanticTextValue text) when SemanticStreamIdFormatter.TryFormatText(text.Value, out var formatted, out _) => formatted,
        (SemanticPrimitiveType.Uuid, SemanticTextValue uuid) when SemanticStreamIdFormatter.TryFormatUuidText(uuid.Value, out var formatted, out _) => formatted,
        (SemanticPrimitiveType.WholeNumber, SemanticNumberValue number) when decimal.Truncate(number.Value) == number.Value &&
            SemanticStreamIdFormatter.TryFormatInteger(new BigInteger(number.Value), true, out var formatted, out _) => formatted,
        _ => null
    };

    static SemanticPrimitiveType Primitive(SemanticTypeReference type, SemanticApplicationContext context) =>
        type.Kind == SemanticTypeReferenceKind.Concept ? context.Concepts[type.Target].Primitive : type.Primitive;
}
