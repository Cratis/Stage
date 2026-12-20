// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Resolves the calendar and clock requirements of an ordinary query.</summary>
internal static class SemanticQueryCalendarSupport
{
    internal static string? ContextMember(SemanticKeyedQuery query) => query.Calendar is { TimeZone: null } calendar
        ? calendar.ContextMember ?? SemanticCommandClockSupport.BuiltInContextMember
        : null;

    internal static bool UsesContextClock(SemanticKeyedQuery query) => ContextMember(query) is not null && UsesClock(query);

    internal static bool UsesClock(SemanticKeyedQuery query) => UsesClock(query.Where) ||
        (query.Tones is { } tone && tone.Cases.Any(@case => UsesClock(@case.Condition)));

    internal static bool UsesClock(SemanticCondition? condition, SemanticClockKind? kind = null) => condition switch
    {
        SemanticLogicalCondition logical => UsesClock(logical.Left, kind) || UsesClock(logical.Right, kind),
        SemanticComparison { Right.Clock: { } clock } => kind is null || clock.Kind == kind,
        _ => false
    };

    internal static (string? Zone, string? Failure) ScenarioZone(SemanticApplication application, SemanticKeyedQuery query, string? suppliedZone)
    {
        if (ContextMember(query) is { } member)
        {
            return SemanticCommandClockSupport.ContextZone($"Query '{query.Name}'", member, suppliedZone);
        }
        return (query.Calendar?.TimeZone ?? suppliedZone ?? application.TimeZone?.Id ?? "UTC", null);
    }
}
