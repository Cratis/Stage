// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders fixed-calendar clock operands from the existing Arc operation receipt.
/// </summary>
internal static class SemanticCommandClockRendering
{
    // ValidationContext belongs to one validation invocation; never cache a receipt in a reusable validator instance.
    internal static string ValidationInstant(SemanticApplicationContext application) =>
        $"global::{application.RootNamespace}.GeneratedCommands.CommandReceiptTime.ValidatedInstant(validation.RootContextData)";

    internal static void RenderValidationReceipt(CSharpCodeBuilder builder, SemanticApplicationContext application, SemanticCommand? command = null) =>
        builder.Line($"RuleFor(_ => _).Custom((_, validation) => validation.RootContextData[\"Cratis.Stage.CommandReceipt\"] = {Receipt(Instant(application, "operation"), Zone(application, command))});");

    internal static string Instant(SemanticApplicationContext application, string operation) =>
        $"global::{application.RootNamespace}.GeneratedCommands.CommandReceiptTime.InstantAtReceipt({operation})";

    internal static string Occurrence(SemanticApplicationContext application, SemanticCommand command, string operation) =>
        SemanticCommandClockSupport.Uses(command) ? Receipt(Instant(application, operation), Zone(application, command)) : $"global::{application.RootNamespace}.GeneratedCommands.CommandReceiptTime.OccurredAtReceipt({operation})";

    internal static string Zone(SemanticApplicationContext application, SemanticCommand? command = null) =>
        command?.Calendar?.TimeZone ?? application.Application.TimeZone?.Id ?? "UTC";

    internal static string DateOf(string instant, string zone) =>
        $"global::System.DateOnly.FromDateTime({(zone == "UTC" ? $"({instant}).UtcDateTime" : $"{InZone(instant, zone)}.DateTime")})";

    internal static string Operand(SemanticClockOperand clock, string instant, string zone = "UTC")
    {
        if (clock.Kind == SemanticClockKind.Today) return Today(clock, instant, zone);
        if (clock.Kind != SemanticClockKind.Now) throw UnsupportedSemanticRendering.For(nameof(SemanticClockOperand), clock.Kind);
        var offset = Offset(clock, instant);
        return clock.DateOf ? DateOf(offset, zone) : offset;
    }

    static string Receipt(string instant, string zone) => zone == "UTC" ? instant : $"{InZone(instant, zone)}.ToUniversalTime()";

    static string InZone(string instant, string zone) => zone == "UTC" ? instant :
        $"global::System.TimeZoneInfo.ConvertTime({instant}, global::System.TimeZoneInfo.FindSystemTimeZoneById({CSharpCodeBuilder.StringLiteral(zone)}))";

    static string Today(SemanticClockOperand clock, string instant, string zone)
    {
        if (clock.Unit != SemanticClockUnit.Day || clock.DateOf) throw UnsupportedSemanticRendering.For(nameof(SemanticClockOperand), clock.Kind);
        return $"{DateOf(instant, zone)}.AddDays({clock.Amount.ToString(CultureInfo.InvariantCulture)})";
    }

    static string Offset(SemanticClockOperand clock, string instant)
    {
        if (clock.Amount == 0) return instant;
        var amount = clock.Amount.ToString(CultureInfo.InvariantCulture);
        return clock.Unit switch
        {
            SemanticClockUnit.Day => $"({instant}).AddHours(24d * {amount})",
            SemanticClockUnit.Hour => $"({instant}).AddHours({amount})",
            SemanticClockUnit.Minute => $"({instant}).AddMinutes({amount})",
            _ => throw UnsupportedSemanticRendering.For(nameof(SemanticClockUnit), clock.Unit)
        };
    }
}
