// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders command clock operands from the existing Arc operation receipt.
/// </summary>
internal static class SemanticCommandClockRendering
{
    internal const string UtcZone = "global::System.TimeZoneInfo.Utc";
    const string ValidationCalendarKey = "Cratis.Stage.CommandCalendar";

    // ValidationContext belongs to one validation invocation; never cache a receipt in a reusable validator instance.
    internal static string ValidationInstant(SemanticApplicationContext application) =>
        $"global::{application.RootNamespace}.GeneratedCommands.CommandReceiptTime.ValidatedInstant(validation.RootContextData)";

    internal static void RenderValidationReceipt(CSharpCodeBuilder builder, SemanticApplicationContext application) =>
        builder.Line($"RuleFor(_ => _).Custom((_, validation) => validation.RootContextData[\"Cratis.Stage.CommandReceipt\"] = {Instant(application, "operation")});");

    internal static string Instant(SemanticApplicationContext application, string operation) =>
        $"global::{application.RootNamespace}.GeneratedCommands.CommandReceiptTime.InstantAtReceipt({operation})";

    internal static string Occurrence(SemanticApplicationContext application, SemanticCommand command, string operation) =>
        SemanticCommandClockSupport.Uses(command) ? Instant(application, operation) : $"global::{application.RootNamespace}.GeneratedCommands.CommandReceiptTime.OccurredAtReceipt({operation})";

    internal static string CalendarType(SemanticApplicationContext context) => $"global::{context.RootNamespace}.GeneratedCommands.ICommandCalendarZones";

    internal static string CalendarError(SemanticApplicationContext context) => $"global::{context.RootNamespace}.GeneratedCommands.CommandCalendarUnavailable";

    internal static string Resolve(SemanticApplicationContext context, SemanticCommand command, string zones) =>
        $"global::{context.RootNamespace}.GeneratedCommands.CommandCalendar.Resolve({zones}, {CSharpCodeBuilder.StringLiteral(command.Name)}, {CSharpCodeBuilder.StringLiteral(SemanticCommandClockSupport.ContextMember(command)!)})";

    internal static string ValidationZone(SemanticApplicationContext context, SemanticCommand command) =>
        Zone(context, command, $"(global::System.TimeZoneInfo)validation.RootContextData[\"{ValidationCalendarKey}\"]");

    internal static void RenderCalendarValidation(CSharpCodeBuilder builder, SemanticApplicationContext context, SemanticCommand command, string name) =>
        builder.BlankLine()
            .Line("/// <inheritdoc/>")
            .OpenBlock($"protected override bool PreValidate(global::FluentValidation.ValidationContext<{name}> validation, global::FluentValidation.Results.ValidationResult result)")
            .OpenBlock("try")
            .Line($"validation.RootContextData[\"{ValidationCalendarKey}\"] = {Resolve(context, command, "_calendarZones")};")
            .EndBlock()
            .OpenBlock($"catch ({CalendarError(context)} error)")
            .Line("result.Errors.Add(new global::FluentValidation.Results.ValidationFailure(string.Empty, error.Message));")
            .Line("return false;")
            .EndBlock()
            .Line("return base.PreValidate(validation, result);")
            .EndBlock();

    internal static string Zone(SemanticApplicationContext application, SemanticCommand command, string? contextualZone = null) =>
        SemanticCommandClockSupport.ContextMember(command) is not null
            ? contextualZone ?? throw UnsupportedSemanticRendering.For(nameof(SemanticCommandCalendar), command.Name)
            : FixedZone(SemanticCommandClockSupport.FixedZone(application.Application, command));

    internal static string FixedZone(string id) => id == "UTC" ? UtcZone :
        $"global::System.TimeZoneInfo.FindSystemTimeZoneById({CSharpCodeBuilder.StringLiteral(id)})";

    internal static string DateOf(string instant, string zone) =>
        $"global::System.DateOnly.FromDateTime({(zone == UtcZone ? $"({instant}).UtcDateTime" : $"global::System.TimeZoneInfo.ConvertTime({instant}, {zone}).DateTime")})";

    internal static string Operand(SemanticClockOperand clock, string instant, string zone = UtcZone)
    {
        if (clock.AmountFrom is not null) throw UnsupportedSemanticRendering.For(nameof(SemanticClockOperand.AmountFrom), clock.Kind);
        if (clock.Kind == SemanticClockKind.Today) return Today(clock, instant, zone);
        if (clock.Kind != SemanticClockKind.Now) throw UnsupportedSemanticRendering.For(nameof(SemanticClockOperand), clock.Kind);
        var offset = Offset(clock, instant);
        return clock.DateOf ? DateOf(offset, zone) : offset;
    }

    internal static string AmountHelper(SemanticApplicationContext application) => $"global::{application.RootNamespace}.GeneratedCommands.CommandClockAmount";

    internal static string ValueOperand(SemanticClockOperand clock, string instant, string zone, string value, SemanticApplicationContext application)
    {
        var reference = clock.AmountFrom!;
        var path = CSharpCodeBuilder.StringLiteral(reference.Read is { } read ? $"{read}.{reference.Property}" : reference.Property.ToString());
        var sign = clock.Amount.ToString(CultureInfo.InvariantCulture);
        var helper = AmountHelper(application);
        if (clock.Kind == SemanticClockKind.Today) return $"{helper}.Today({DateOf(instant, zone)}, {value}, {sign}, {path})";
        var unit = clock.Unit switch
        {
            SemanticClockUnit.Day => "TicksPerDay",
            SemanticClockUnit.Hour => "TicksPerHour",
            SemanticClockUnit.Minute => "TicksPerMinute",
            _ => throw UnsupportedSemanticRendering.For(nameof(SemanticClockUnit), clock.Unit)
        };
        var offset = $"{helper}.Now({instant}, {value}, {sign}, global::System.TimeSpan.{unit}, {path})";
        return clock.DateOf ? DateOf(offset, zone) : offset;
    }

    internal static string NumericAmount(SemanticProperty property, string access) =>
        property.Type.Kind == SemanticTypeReferenceKind.Concept ? $"{access}?.Value" : access;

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
