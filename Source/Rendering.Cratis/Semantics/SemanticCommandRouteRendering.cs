// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Numerics;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Resolves command route identities inside the handler, after authorization and validation.
/// </summary>
/// <param name="command">The routed command.</param>
/// <param name="context">The indexed semantic application.</param>
/// <param name="locals">The command's shared Handle name allocator.</param>
internal sealed class SemanticCommandRouteRendering(SemanticCommand command, SemanticApplicationContext context, SemanticHandleLocals locals)
{
    readonly List<StreamIdCheck> _checks = [];

    internal bool HasChecks => _checks.Count > 0;

    internal bool HasOverrides => SemanticCommandEventEntries.For(command).Any(produced => produced.Route is not null);

    string Helper => $"global::{context.RootNamespace}.GeneratedEventSources.StreamIds";

    internal string? StreamId()
    {
        if (command.Route is not { } route) return null;

        return StreamId(route, string.Empty);
    }

    /// <summary>
    /// Renders the wrapper routing metadata of a production that overrides the command route.
    /// </summary>
    /// <param name="produced">The production.</param>
    /// <param name="index">The production's position, which keeps its checked stream id locals apart from the command's.</param>
    /// <returns>The wrapper initializers, or none when the production follows the command route.</returns>
    /// <remarks>
    /// Arc 22.112.1 CommandTransactionAppender.ResolveDefinition takes the wrapper's EventSource and
    /// EventStream together and inherits nothing of the command's definition. ResolveRouting replaces the
    /// stream id only when the wrapper's differs from EventStreamId.Default, so a keyed override sets it from its own
    /// wrapper. An unkeyed override under a keyed command route, and a literal "Default" stream id, are not proven
    /// equivalent and are refused by STAGE-ESM-036 before rendering.
    /// </remarks>
    internal IEnumerable<string> Override(SemanticProducedEvent produced, int index)
    {
        if (produced.Route is not { } route) yield break;
        var source = context.Application.EventSources.Single(source => source.Id == route.Source);
        var stream = source.Streams.Single(stream => stream.Id == route.Stream);
        yield return $"EventSource = typeof(global::{SemanticEventSourceArtifactRenderer.Namespace(context)}.{SemanticEventSourceArtifactRenderer.ClassName(source)})";
        yield return $"EventStream = {SemanticEventSourceArtifactRenderer.StreamReference(source, stream, context)}";
        if (StreamId(route, $"production{index}") is { } streamId)
        {
            yield return $"EventStreamId = {streamId}";
        }
    }

    /// <summary>
    /// Collects the checked stream id parts of every override and then the command route.
    /// </summary>
    /// <remarks>
    /// The executor resolves every production override before the command route (SemanticRunContext.TryResolveRoute), so
    /// the first refused part reports the same property in the generated Handle().
    /// </remarks>
    internal void Collect()
    {
        foreach (var (produced, index) in SemanticCommandEventEntries.For(command).Select((produced, index) => (produced, index)))
        {
            _ = Override(produced, index).ToArray();
        }

        StreamId();
    }

    internal void RenderChecks(CSharpCodeBuilder builder, string result)
    {
        foreach (var (expression, variable, members, method, message) in _checks)
        {
            builder.OpenBlock($"if (!{Helper}.{method}({expression}, out var {variable}))")
                .Line($"return {result}.FromT1(global::Cratis.Arc.Validation.ValidationResult.Error({message}, [{string.Join(", ", members.Select(CSharpCodeBuilder.StringLiteral))}]));")
                .EndBlock();
        }
    }

    static string TextFailureMessage(string expression, string member)
    {
        var empty = CSharpCodeBuilder.StringLiteral(SemanticStreamIdFormatter.FailureMessage(StreamIdFormatFailure.Empty));
        var invalid = CSharpCodeBuilder.StringLiteral($"Stream id property '{member}' must be nonempty, well-formed Unicode NFC text.");
        return $"{expression}.Length == 0 ? {empty} : {invalid}";
    }

    string? StreamId(SemanticCommandRoute route, string scope)
    {
        var source = context.Application.EventSources.Single(source => source.Id == route.Source);
        var stream = source.Streams.Single(stream => stream.Id == route.Stream);
        if (stream.StreamIdType is { } type)
        {
            var value = route.StreamId!;
            if (stream.StreamIdPrefix is { } prefix && value is SemanticValueExpression literal)
            {
                if (!SemanticStreamIdFormatter.TryFormatText(prefix + FormatLiteral(Primitive(type), literal.Value), out var joined, out _))
                {
                    throw UnsupportedSemanticRendering.For("literal stream identity", Primitive(type));
                }

                return CSharpCodeBuilder.StringLiteral(joined!);
            }

            return Prefix(stream, Scalar(type, value, 0, scope), [(type, value)], scope);
        }
        if (stream.StreamIdParts.IsDefaultOrEmpty) return null;
        var parts = stream.StreamIdParts.Select(part => route.StreamIdParts.Single(mapping => mapping.Part == part.Name).Value).ToArray();
        var expressions = stream.StreamIdParts.Select((part, index) => Scalar(part.Type, parts[index], index, scope));
        var composite = $"{Helper}.Composite({string.Join(", ", expressions)})";
        return Prefix(stream, composite, stream.StreamIdParts.Select((part, index) => (part.Type, parts[index])), scope);
    }

    string Prefix(SemanticEventStream stream, string key, IEnumerable<(SemanticTypeReference Type, SemanticExpression Value)> parts, string scope)
    {
        if (stream.StreamIdPrefix is not { } prefix) return key;
        var joined = $"{CSharpCodeBuilder.StringLiteral(prefix)} + {key}";

        // Text can break NFC at the join, and in any composite part, because escaping puts a letter in front of a combining mark.
        var members = parts
            .Where(part => Primitive(part.Type) == SemanticPrimitiveType.Text)
            .Select(part => part.Value)
            .OfType<SemanticResolvedExpression>()
            .Select(resolved => context.MemberNames.Property(command.Properties.Single(property => property.Id == resolved.Target)))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (members.Length == 0) return joined;

        var variable = locals.Name(scope.Length == 0 ? "prefixedStreamId" : $"{scope}PrefixedStreamId");
        var names = string.Join(", ", members.Select(member => $"'{member}'"));
        AddCheck(new(joined, variable, members, "TryText", CSharpCodeBuilder.StringLiteral($"The stream id built from {names} must be Unicode NFC.")));
        return variable;
    }

    SemanticPrimitiveType Primitive(SemanticTypeReference type) =>
        type.Kind == SemanticTypeReferenceKind.Concept ? context.Concepts[type.Target].Primitive : type.Primitive;

    string Scalar(SemanticTypeReference type, SemanticExpression value, int index, string scope)
    {
        var primitive = Primitive(type);
        if (value is SemanticValueExpression literal)
        {
            return CSharpCodeBuilder.StringLiteral(FormatLiteral(primitive, literal.Value));
        }

        var property = command.Properties.Single(property => property.Id == ((SemanticResolvedExpression)value).Target);
        var member = context.MemberNames.Property(property);
        var expression = type.Kind == SemanticTypeReferenceKind.Concept ? $"{member}.Value" : member;
        if (primitive is SemanticPrimitiveType.Text or SemanticPrimitiveType.WholeNumber)
        {
            var variable = locals.Name(scope.Length == 0 ? $"streamIdPart{index}" : $"{scope}StreamIdPart{index}");
            var method = primitive == SemanticPrimitiveType.Text ? "TryText" : "TryInteger";
            var message = primitive == SemanticPrimitiveType.Text
                ? TextFailureMessage(expression, member)
                : CSharpCodeBuilder.StringLiteral($"Stream id property '{member}' must be between -9007199254740991 and 9007199254740991.");
            AddCheck(new(expression, variable, [member], method, message));
            return variable;
        }
        return primitive switch
        {
            SemanticPrimitiveType.Uuid => $"{Helper}.Uuid({expression})",
            _ => throw UnsupportedSemanticRendering.For(nameof(SemanticPrimitiveType), primitive)
        };
    }

    void AddCheck(StreamIdCheck check)
    {
        if (_checks.TrueForAll(existing => existing.Variable != check.Variable)) _checks.Add(check);
    }

    static string FormatLiteral(SemanticPrimitiveType primitive, SemanticValue value)
    {
        string? formatted = null;
        var valid = (primitive, value) switch
        {
            (SemanticPrimitiveType.Text, SemanticTextValue text) => SemanticStreamIdFormatter.TryFormatText(text.Value, out formatted, out _),
            (SemanticPrimitiveType.Uuid, SemanticTextValue uuid) => SemanticStreamIdFormatter.TryFormatUuidText(uuid.Value, out formatted, out _),
            (SemanticPrimitiveType.WholeNumber, SemanticNumberValue number) => decimal.Truncate(number.Value) == number.Value && SemanticStreamIdFormatter.TryFormatInteger(new BigInteger(number.Value), true, out formatted, out _),
            _ => false
        };
        if (!valid) throw UnsupportedSemanticRendering.For("literal stream identity", primitive);
        return formatted!;
    }

    sealed record StreamIdCheck(string Expression, string Variable, string[] Members, string Method, string Message);
}
