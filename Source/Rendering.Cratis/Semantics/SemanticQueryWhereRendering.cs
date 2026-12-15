// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders a query's fixed row filter as an instance method of the read model that the generated snapshot query applies to each row before any tone.
/// </summary>
/// <remarks>
/// Clock operands use one Arc reading for the snapshot: the local date for today and the captured instant for now.
/// </remarks>
internal static class SemanticQueryWhereRendering
{
    internal static bool UsesClock(SemanticKeyedQuery query) => SemanticQueryCalendarSupport.UsesClock(query.Where);

    internal static string MatchName(string methodName) => $"Matches{methodName}";

    internal static string MatchArguments(SemanticKeyedQuery query) => string.Join(", ", ClockParts(query).Select(part => part.Argument));

    internal static string? Rejection(SemanticApplicationContext context, SemanticKeyedQuery query, SemanticReadModel? readModel)
    {
        if (query.Where is not { } where) return null;
        if (query.Delivery == SemanticQueryDelivery.Live)
        {
            return $"Query '{query.Name}' declares a fixed row filter on a live query, which Stage refuses: a live result is re-evaluated only at the clock boundary, not per change.";
        }

        if (readModel is null || query is not { Cardinality: SemanticQueryCardinality.Many, Delivery: SemanticQueryDelivery.Snapshot } || context.PerformedQueries.Contains(query.Id))
        {
            return $"Query '{query.Name}' declares a fixed row filter, which Stage renders only for a snapshot collection query that the generated read model answers (delivery {query.Delivery}, cardinality {query.Cardinality}, performed by a specification: {context.PerformedQueries.Contains(query.Id)}).";
        }

        if (UsesClock(query) && query.Calendar is null && !SemanticCommandClockSupport.FixedCalendar(context.Application))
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
