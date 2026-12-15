// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Renders an operation calendar for queries that read the clock.</summary>
internal static class SemanticQueryCalendarRendering
{
    internal static string? ZonesParameter(SemanticKeyedQuery query, SemanticApplicationContext context) => SemanticQueryCalendarSupport.ContextMember(query) is null
        ? null
        : $"global::{context.RootNamespace}.GeneratedCommands.ICommandCalendarZones queryCalendarZones";

    internal static void BindZone(CSharpCodeBuilder builder, SemanticKeyedQuery query, SemanticApplicationContext context)
    {
        if (SemanticQueryCalendarSupport.ContextMember(query) is not { } member) return;
        builder.Line($"var queryZone = global::{context.RootNamespace}.GeneratedQueries.QueryCalendar.Resolve(queryCalendarZones, {CSharpCodeBuilder.StringLiteral(query.Name)}, {CSharpCodeBuilder.StringLiteral(member)});");
    }

    internal static string Zone(SemanticKeyedQuery query, SemanticApplicationContext context) => query.Calendar switch
    {
        { TimeZone: { } id } => SemanticCommandClockRendering.FixedZone(id),
        not null => "queryZone",
        _ => SemanticQueryToneRendering.Zone(context)
    };

    internal static string Describe(SemanticKeyedQuery query, string rejection) => query.Calendar is null
        ? rejection
        : $"The query calendar on '{query.Name}' cannot render: {rejection}";
}
