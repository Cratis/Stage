// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders query tones: the words and the tone of the first case whose condition holds (otherwise the fallback, or null) as two nullable
/// members of the read model, computed from the row and, for a clock case, from Arc's local date.
/// </summary>
/// <remarks>
/// The decoration is an instance method: Arc reads a static method that returns the read model as a query. A declared fixed time zone becomes Arc's operation zone and so overrides a tenant's calendar; a model without a zone reads Arc's application zone.
/// </remarks>
internal static class SemanticQueryToneRendering
{
    internal static bool UsesClock(SemanticQueryTone tone) => tone.Cases.Any(@case => SemanticQueryCalendarSupport.UsesClock(@case.Condition));

    internal static string? Rejection(SemanticApplicationContext context, SemanticKeyedQuery query, SemanticReadModel? readModel)
    {
        if (query.Tones is not { } tone) return null;
        if (readModel is null || query is not { Cardinality: SemanticQueryCardinality.Many, Delivery: SemanticQueryDelivery.Snapshot or SemanticQueryDelivery.Live } || context.PerformedQueries.Contains(query.Id))
        {
            return $"Query '{query.Name}' declares a tone, which Stage renders only for a snapshot or live collection query that the generated read model answers.";
        }

        var names = new[] { tone.Field, tone.ToneField }.Select(Identifiers.ToPascalCase).ToArray();
        if (names[0] == names[1] || names.Any(name => readModel.Properties.Any(property => context.MemberNames.Property(property) == name)))
        {
            return $"Query '{query.Name}' declares tone '{tone.Field}', whose members collide with a property of read model '{readModel.Name}'.";
        }

        if (UsesClock(tone) && query.Calendar is null && !SemanticCommandClockSupport.FixedCalendar(context.Application))
        {
            return $"Query '{query.Name}' declares a clock tone, which Stage renders only for a fixed or default time zone.";
        }

        return tone.Cases.All(@case => CanRender(@case.Condition, readModel, context))
            ? null
            : $"Query '{query.Name}' declares a tone condition Stage cannot render: it compares a Date property with today, or a text, boolean or missing value.";
    }

    internal static bool UsesLiteralClockTone(SemanticKeyedQuery query) =>
        query is { Calendar.TimeZone: not null, Tones: { } tone } && UsesClock(tone);

    internal static ImmutableArray<SemanticProperty> SpecificationResultProperties(SemanticReadModel readModel, SemanticKeyedQuery query, bool liveCalendar)
    {
        if (!liveCalendar || !UsesLiteralClockTone(query)) return readModel.Properties;
        var tone = query.Tones!;
        var type = SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.Text, isOptional: tone.Otherwise is null);
        return [.. readModel.Properties,
            new(SemanticQueryTone.ResultFieldId(query.Id, tone.Field), tone.Field, type, false),
            new(SemanticQueryTone.ResultFieldId(query.Id, tone.ToneField), tone.ToneField, type, false)];
    }

    internal static IEnumerable<(string Name, string Summary)> Members(IEnumerable<SemanticKeyedQuery> queries) =>
        queries.Where(query => query.Tones is not null).SelectMany(query => new[]
        {
            (Identifiers.ToPascalCase(query.Tones!.Field), $"Gets the words that describe {Identifiers.ToWords(query.Tones.Field)}, or null when no case matches."),
            (Identifiers.ToPascalCase(query.Tones.ToneField), $"Gets the tone of {Identifiers.ToWords(query.Tones.Field)}: success, warning or danger, or null when no case matches.")
        }).DistinctBy(member => member.Item1);

    internal static string ApplyName(string methodName) => $"Tone{methodName}";

    internal static void RenderApply(CSharpCodeBuilder builder, SemanticKeyedQuery query, SemanticReadModel readModel, string methodName, SemanticApplicationContext context)
    {
        var tone = query.Tones!;
        var readModelName = Identifiers.ToPascalCase(readModel.Name);
        var words = Identifiers.ToPascalCase(tone.Field);
        var severity = Identifiers.ToPascalCase(tone.ToneField);
        var parameters = UsesClock(tone) ? "global::System.DateOnly today" : string.Empty;
        builder.BlankLine().Summary($"Decorates a row of {Identifiers.ToWords(query.Name)} with {Identifiers.ToWords(tone.Field)}: the first matching case wins.")
            .OpenBlock($"{readModelName} {ApplyName(methodName)}({parameters})");
        foreach (var @case in tone.Cases)
        {
            builder.Line($"if ({Condition(@case.Condition, readModel, context)}) return this with {{ {words} = {Literal(@case.Outcome.Label)}, {severity} = {Literal(@case.Outcome.Tone)} }};");
        }

        builder.Line(tone.Otherwise is { } otherwise
            ? $"return this with {{ {words} = {Literal(otherwise.Label)}, {severity} = {Literal(otherwise.Tone)} }};"
            : $"return this with {{ {words} = null, {severity} = null }};")
            .EndBlock();
    }

    internal static string Zone(SemanticApplicationContext context) => context.Application.TimeZone is { } zone
        ? $"global::System.TimeZoneInfo.FindSystemTimeZoneById({CSharpCodeBuilder.StringLiteral(zone.Id)})"
        : "null";

    internal static bool CanRender(SemanticCondition condition, SemanticReadModel readModel, SemanticApplicationContext context, bool allowNow = false) => condition switch
    {
        SemanticLogicalCondition logical => Enum.IsDefined(logical.Operator) && CanRender(logical.Left, readModel, context, allowNow) && CanRender(logical.Right, readModel, context, allowNow),
        SemanticComparison comparison => Enum.IsDefined(comparison.Operator) && CanRenderComparison(comparison, readModel, allowNow),
        _ => false
    };

    internal static string Condition(SemanticCondition condition, SemanticReadModel readModel, SemanticApplicationContext context) => condition switch
    {
        SemanticLogicalCondition logical => $"({Condition(logical.Left, readModel, context)} {(logical.Operator == SemanticLogicalOperator.And ? "&&" : "||")} {Condition(logical.Right, readModel, context)})",
        SemanticComparison comparison => Comparison(comparison, readModel, context),
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticCondition), condition.GetType().Name)
    };

    static string Literal(string value) => CSharpCodeBuilder.StringLiteral(value);

    static bool CanRenderComparison(SemanticComparison comparison, SemanticReadModel readModel, bool allowNow)
    {
        var left = comparison.Left;
        if (!comparison.Left.Arithmetic.IsDefaultOrEmpty || !comparison.Right.Arithmetic.IsDefaultOrEmpty) return false;
        if (!left.Property.IsSet || left.Read is not null || left.CallerId || left.CallerUserName || left.DateOf || left.Clock is not null || comparison.Right.Read is not null || comparison.Right.CallerId || comparison.Right.CallerUserName || comparison.Right.DateOf) return false;
        if (Primitive(left, readModel) is not { } primitive) return false;
        if (comparison.Right.Clock is { } clock)
        {
            return !comparison.Right.Property.IsSet && (primitive, clock) switch
            {
                (SemanticPrimitiveType.Date, { Kind: SemanticClockKind.Today, Unit: SemanticClockUnit.Day, DateOf: false }) => true,
                (SemanticPrimitiveType.DateTime, { Kind: SemanticClockKind.Now, Unit: SemanticClockUnit.Minute or SemanticClockUnit.Hour or SemanticClockUnit.Day, DateOf: false, AmountFrom: null }) => allowNow,
                _ => false
            };
        }

        if (comparison.Right.Property.IsSet) return false;
        return (comparison.Right.Value, primitive) switch
        {
            (SemanticNullValue, _) => true,
            (SemanticTextValue, SemanticPrimitiveType.Text) => comparison.Operator is SemanticComparisonOperator.Equal or SemanticComparisonOperator.NotEqual,
            (SemanticBooleanValue, SemanticPrimitiveType.Boolean) => comparison.Operator is SemanticComparisonOperator.Equal or SemanticComparisonOperator.NotEqual,
            _ => false
        };
    }

    static SemanticPrimitiveType? Primitive(SemanticConditionOperand operand, SemanticReadModel readModel) =>
        readModel.Properties.FirstOrDefault(property => property.Id == operand.Property)?.Type is { IsCollection: false, Kind: SemanticTypeReferenceKind.Primitive } type ? type.Primitive : null;

    static string Comparison(SemanticComparison comparison, SemanticReadModel readModel, SemanticApplicationContext context)
    {
        var property = readModel.Properties.Single(property => property.Id == comparison.Left.Property);
        var member = context.MemberNames.Property(property);
        var optional = property.Type.IsOptional;
        var symbol = Symbol(comparison.Operator);

        // A missing value matches only a comparison to null for equality; every other comparison to a missing value is false.
        if (comparison.Right.Value is SemanticNullValue)
        {
            return comparison.Operator == SemanticComparisonOperator.Equal && optional ? $"{member} is null" : "false";
        }

        var guard = optional ? $"{member} is not null && " : string.Empty;
        if (comparison.Right.Clock is { } clock)
        {
            var value = optional ? $"{member}.Value" : member;
            var boundary = clock.Kind == SemanticClockKind.Now
                ? SemanticCommandClockRendering.Operand(clock, "now")
                : $"today.AddDays({clock.Amount.ToString(CultureInfo.InvariantCulture)})";
            return $"({guard}{value}.CompareTo({boundary}) {symbol} 0)";
        }

        var literal = comparison.Right.Value switch
        {
            SemanticTextValue text => CSharpCodeBuilder.StringLiteral(text.Value),
            SemanticBooleanValue flag => flag.Value ? "true" : "false",
            _ => throw UnsupportedSemanticRendering.For(nameof(SemanticCondition), comparison.Right.Value?.GetType().Name ?? "null")
        };
        return $"({guard}{member} {symbol} {literal})";
    }

    static string Symbol(SemanticComparisonOperator comparison) => comparison switch
    {
        SemanticComparisonOperator.Equal => "==",
        SemanticComparisonOperator.NotEqual => "!=",
        SemanticComparisonOperator.LessThan => "<",
        SemanticComparisonOperator.LessThanOrEqual => "<=",
        SemanticComparisonOperator.GreaterThan => ">",
        SemanticComparisonOperator.GreaterThanOrEqual => ">=",
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticComparisonOperator), comparison)
    };
}
