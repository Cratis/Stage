// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders a query's fixed row filter as an instance method of the read model that the generated query applies to each row before any tone.
/// </summary>
/// <remarks>
/// Clock operands use one Arc reading per evaluation: the local date for today and the captured instant for now.
/// </remarks>
internal static class SemanticQueryWhereRendering
{
    internal static bool UsesClock(SemanticKeyedQuery query) => SemanticQueryCalendarSupport.UsesClock(query.Where);

    internal static string MatchName(string methodName) => $"Matches{methodName}";

    internal static string MatchArguments(SemanticKeyedQuery query) => string.Join(", ", ClockParts(query).Select(part => part.Argument));

    internal static string? Rejection(SemanticApplicationContext context, SemanticKeyedQuery query, SemanticReadModel? readModel)
    {
        if (query.Where is not { } where) return null;
        if (query.Delivery == SemanticQueryDelivery.Live && !HasObservableSource(context, query))
        {
            return $"Query '{query.Name}' declares a fixed row filter on a live query, which Stage refuses: a live result is re-evaluated only at the clock boundary, not per change.";
        }

        if (readModel is null || query is not { Cardinality: SemanticQueryCardinality.Many, Delivery: SemanticQueryDelivery.Snapshot or SemanticQueryDelivery.Live } || context.PerformedQueries.Contains(query.Id))
        {
            return $"Query '{query.Name}' declares a fixed row filter, which Stage renders only for a snapshot collection query that the generated read model answers (delivery {query.Delivery}, cardinality {query.Cardinality}, performed by a specification: {context.PerformedQueries.Contains(query.Id)}).";
        }

        // Without a query calendar, the declared request context does not affect the application zone.
        if (UsesClock(query) && query.Calendar is null && !SemanticCommandClockSupport.RenderableCalendar(context.Application))
        {
            return $"Query '{query.Name}' declares a clock row filter, which Stage renders only for a fixed or default time zone.";
        }

        return SemanticQueryToneRendering.CanRender(where, readModel, context, allowNow: true)
            ? null
            : $"Query '{query.Name}' declares a row filter condition Stage cannot render: it compares a Date property with today, or a text, boolean or missing value.";
    }

    internal static void RenderMatch(CSharpCodeBuilder builder, SemanticKeyedQuery query, SemanticReadModel readModel, string methodName, SemanticApplicationContext context)
    {
        var parameters = string.Join(", ", ClockParts(query).Select(part => part.Parameter));
        builder.BlankLine().Summary($"Gets whether a row is kept by the fixed row filter of {Identifiers.ToWords(query.Name)}.")
            .OpenBlock($"bool {MatchName(methodName)}({parameters})")
            .Line($"return {SemanticQueryToneRendering.Condition(query.Where!, readModel, context)};")
            .EndBlock();
    }

    internal static string NextBoundary(SemanticKeyedQuery query, string methodName) =>
        SemanticQueryCalendarSupport.UsesClock(query.Where, SemanticClockKind.Now) ? $"Next{methodName}Boundary(rows, reading)" : LocalDateBoundary(query);

    internal static void RenderBoundaries(CSharpCodeBuilder builder, SemanticKeyedQuery query, SemanticReadModel readModel, string methodName, SemanticApplicationContext context)
    {
        if (!SemanticQueryCalendarSupport.UsesClock(query.Where, SemanticClockKind.Now)) return;
        var readModelName = Identifiers.ToPascalCase(readModel.Name);
        builder.BlankLine().OpenBlock($"static global::System.DateTimeOffset? Next{methodName}Boundary(global::System.Collections.Generic.IEnumerable<{readModelName}> rows, global::Cratis.Arc.Calendar.ClockReading reading)")
            .Line($"global::System.DateTimeOffset? next = {LocalDateBoundary(query)};")
            .OpenBlock("foreach (var row in rows)");
        foreach (var (comparison, clock) in NowComparisons(query.Where!).Distinct())
        {
            var member = context.MemberNames.Property(readModel.Properties.Single(property => property.Id == comparison.Left.Property));
            foreach (var offset in BoundaryOffsets(comparison.Operator, clock))
            {
                builder.Line($"Include(row.{member}, {offset.ToString(CultureInfo.InvariantCulture)}m);");
            }
        }

        builder.EndBlock().Line("return next;").BlankLine()
            .OpenBlock("void Include(global::System.DateTimeOffset? value, decimal offset)")
            .Line("if (value is not { } instant) return;")
            .Line("var ticks = instant.UtcTicks - offset;")
            .Line("if (ticks <= reading.Instant.UtcTicks || ticks > global::System.DateTimeOffset.MaxValue.UtcTicks) return;")
            .Line("var candidate = new global::System.DateTimeOffset((long)ticks, global::System.TimeSpan.Zero);")
            .Line("if (next is null || candidate < next.Value) next = candidate;")
            .EndBlock().EndBlock();
    }

    static bool HasObservableSource(SemanticApplicationContext context, SemanticKeyedQuery query) =>
        context.Projections.Values.Any(projection => projection.ReadModel == query.ReadModel) ||
        context.Reducers.Any(reducer => reducer.ReadModel == query.ReadModel);

    static IEnumerable<decimal> BoundaryOffsets(SemanticComparisonOperator comparison, SemanticClockOperand clock)
    {
        var unit = clock.Unit switch
        {
            SemanticClockUnit.Minute => TimeSpan.TicksPerMinute,
            SemanticClockUnit.Hour => TimeSpan.TicksPerHour,
            _ => TimeSpan.TicksPerDay
        };
        var offset = clock.Amount * (decimal)unit;

        // Some comparisons flip at equality, others one tick after; equality and inequality can flip at both.
        if (comparison is not (SemanticComparisonOperator.LessThan or SemanticComparisonOperator.GreaterThanOrEqual)) yield return offset;
        if (comparison is not (SemanticComparisonOperator.LessThanOrEqual or SemanticComparisonOperator.GreaterThan)) yield return offset - 1;
    }

    static string LocalDateBoundary(SemanticKeyedQuery query) =>
        SemanticQueryCalendarSupport.UsesClock(query.Where, SemanticClockKind.Today) ||
        (query.Tones is { } tone && SemanticQueryToneRendering.UsesClock(tone))
            ? "global::Cratis.Arc.Calendar.LocalDateChanges.NextLocalDateChange(reading.Zone, reading.Instant)"
            : "null";

    static IEnumerable<(SemanticComparison Comparison, SemanticClockOperand Clock)> NowComparisons(SemanticCondition condition) => condition switch
    {
        SemanticComparison { Right.Clock: { Kind: SemanticClockKind.Now } clock } comparison => [(comparison, clock)],
        SemanticLogicalCondition logical => NowComparisons(logical.Left).Concat(NowComparisons(logical.Right)),
        _ => []
    };

    static IEnumerable<(string Parameter, string Argument)> ClockParts(SemanticKeyedQuery query)
    {
        if (SemanticQueryCalendarSupport.UsesClock(query.Where, SemanticClockKind.Today))
        {
            yield return ("global::System.DateOnly today", "reading.Today");
        }

        if (SemanticQueryCalendarSupport.UsesClock(query.Where, SemanticClockKind.Now))
        {
            yield return ("global::System.DateTimeOffset now", "reading.Instant");
        }
    }
}
