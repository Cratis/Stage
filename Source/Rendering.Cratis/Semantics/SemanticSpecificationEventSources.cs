// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

internal static class SemanticSpecificationEventSources
{
    /// <summary>
    /// Gets the event source the specification's action appends to, which a sourceless given shares.
    /// </summary>
    /// <param name="application">The application.</param>
    /// <param name="specification">The specification.</param>
    /// <param name="command">The command the specification executes, when it has one.</param>
    /// <returns>The action's source, or none when the specification has no action source.</returns>
    /// <exception cref="UnsupportedSemanticRendering">The action's source cannot be decided before the facts it depends on exist.</exception>
    internal static SemanticEventSourceIdentity? ActionSource(SemanticApplication application, SemanticSpecification specification, SemanticCommand? command)
    {
        var (source, ambiguous) = SemanticSourcelessGivens.ActionSource(
            specification,
            command,
            () => SemanticProductionPlacement.Taken(application, command!, specification, () => SemanticProductionSelection.Taken(application, command!, specification)));

        return ambiguous
            ? throw UnsupportedSemanticRendering.For(nameof(SemanticSpecification), "a sourceless given whose action event source depends on a view")
            : source;
    }

    // Match the scalar conversions used by the generated scenario when comparing concrete streams.
    internal static string? StorageKey(SemanticApplicationContext context, SemanticEventSourceIdentity source)
    {
        var primitive = SemanticValidationRendering.UnderlyingPrimitive(source.Type, context);
        return (source.Value, primitive) switch
        {
            (SemanticTextValue text, SemanticPrimitiveType.Uuid) when Guid.TryParse(text.Value, out var uuid) => uuid.ToString(),
            (SemanticTextValue text, SemanticPrimitiveType.Text) => text.Value,
            (SemanticTextValue text, SemanticPrimitiveType.Date) when DateOnly.TryParse(text.Value, CultureInfo.InvariantCulture, out var date) => date.ToString(CultureInfo.CurrentCulture),
            (SemanticTextValue text, SemanticPrimitiveType.DateTime) when DateTimeOffset.TryParse(text.Value, CultureInfo.InvariantCulture, out var instant) => instant.ToString(CultureInfo.CurrentCulture),
            (SemanticNumberValue number, SemanticPrimitiveType.WholeNumber) => number.Value.ToString("0", CultureInfo.CurrentCulture),
            (SemanticNumberValue number, SemanticPrimitiveType.DecimalNumber) => number.Value.ToString(CultureInfo.CurrentCulture),
            (SemanticBooleanValue boolean, SemanticPrimitiveType.Boolean) => boolean.Value.ToString(),
            _ => null
        };
    }

    internal static string Expression(SemanticApplicationContext context, SemanticTypeSystem types, SemanticSpecificationEvent fact, SemanticSpecification specification)
    {
        if (fact.EventSource is not null) return Expression(context, types, fact, null, string.Empty);

        return Expression(
            context,
            types,
            fact,
            ActionSource(context.Application, specification, specification.When is { } when ? context.Commands[when.Command] : null),
            SemanticSourcelessGivens.NoActionSource(specification));
    }

    internal static string Expression(SemanticApplicationContext context, SemanticTypeSystem types, SemanticSpecificationEvent fact, SemanticEventSourceIdentity? action, string fallback)
    {
        if (fact.EventSource is { } source)
        {
            return types.EventSourceExpression(types.Value(source.Value, source.Type), source.Type);
        }
        if (SemanticSourcelessGivens.NeedsProjectedIdentity(context.Application, fact))
        {
            throw new InvalidOperationException("An observable event source must be supplied before rendering a specification.");
        }

        return action is not null
            ? types.EventSourceExpression(types.Value(action.Value, action.Type), action.Type)
            : CSharpCodeBuilder.StringLiteral(fallback);
    }
}
