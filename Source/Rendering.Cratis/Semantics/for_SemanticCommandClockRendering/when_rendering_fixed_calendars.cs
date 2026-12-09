// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticCommandClockRendering;

public class when_rendering_fixed_calendars : Specification
{
    [Theory]
    [InlineData("today + 1 day", ".AddDays(1)")]
    [InlineData("today - 1 day", ".AddDays(-1)")]
    [InlineData("date of now + 1 day", ".AddHours(24d * 1)")]
    [InlineData("date of now - 1 hour", ".AddHours(-1)")]
    [InlineData("date of now + 1 minute", ".AddMinutes(1)")]
    public void should_render_calendar_and_elapsed_offsets_in_the_correct_order(string clock, string offset)
    {
        var code = SemanticCommandClockRendering.Operand(Clock(clock), "receipt", SemanticCommandClockRendering.FixedZone("Europe/Berlin"));
        code.ShouldContain(offset);
        code.ShouldContain("TimeZoneInfo.FindSystemTimeZoneById(\"Europe/Berlin\")");
        code.ShouldContain("DateOnly.FromDateTime");
        (clock.StartsWith("today", StringComparison.Ordinal) ? code.EndsWith(offset, StringComparison.Ordinal) : code.EndsWith(".DateTime)", StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Theory]
    [InlineData("==", "==")]
    [InlineData("!=", "!=")]
    [InlineData(">", ">")]
    [InlineData(">=", ">=")]
    [InlineData("<", "<")]
    [InlineData("<=", "<=")]
    public void should_render_date_validations_and_resolved_messages(string operation, string symbol)
    {
        foreach (var type in new[] { "Date", "BusinessDate", "Date optional", "BusinessDate optional" })
        {
            var context = Context(type, $"at {operation} today");
            var command = context.Commands.Values.Single();
            var builder = new CSharpCodeBuilder();
            SemanticCommandClockValidationRendering.Render(builder, command.Validations.Single(), command, context);
            var code = builder.ToString();
            code.ShouldContain($".CompareTo(operand) {symbol} 0;");
            code.ShouldContain("operand.ToString(\"yyyy-MM-dd\"");
            code.ShouldContain("ValidatedInstant(validation.RootContextData)");
            code.ShouldContain("Europe/Berlin");
            code.ShouldNotContain("UtcNow");
        }
    }

    [Fact]
    public void should_keep_the_receipt_instant_without_calendar_conversion()
    {
        var context = Context("DateTime", "at == now");
        var command = context.Commands.Values.Single();
        var builder = new CSharpCodeBuilder();
        SemanticCommandClockRendering.RenderValidationReceipt(builder, context);
        var validation = builder.ToString();
        validation.ShouldContain("InstantAtReceipt(operation)");
        validation.ShouldNotContain("TimeZoneInfo.ConvertTime");

        var occurrence = SemanticCommandClockRendering.Occurrence(context, command, "operation");
        Assert.EndsWith(".InstantAtReceipt(operation)", occurrence, StringComparison.Ordinal);
        occurrence.ShouldNotContain("TimeZoneInfo.ConvertTime");
    }

    [Fact]
    public void should_project_concept_properties_in_command_conditions()
    {
        var context = Context("Moment", "require date of at == today");
        var command = context.Commands.Values.Single();
        var code = SemanticConditionRendering.Render(command.Requirements.Single().Condition, new(command.Properties, "command", context, Clock: "receipt", Calendar: SemanticCommandClockRendering.FixedZone("Europe/Berlin")));
        code.ShouldContain("command.At.Value");
        code.ShouldContain("DateOnly.FromDateTime");
        code.ShouldContain("TimeZoneInfo.ConvertTime");
    }

    [Theory]
    [InlineData("at == today", "Date", "2026-03-29", "2026-03-28T23:30:00Z", true)]
    [InlineData("today > at", "Date", "2026-03-29", "2026-03-28T23:30:00Z", false)]
    [InlineData("date of at == today", "Moment", "2026-03-28T18:30:00-05:00", "2026-03-28T23:30:00Z", true)]
    [InlineData("at == today + 1 day", "Date", "2026-03-29", "2026-03-28T22:30:00Z", true)]
    [InlineData("at == date of now + 1 day", "Date", "2026-03-30", "2026-03-28T22:30:00Z", true)]
    [InlineData("at == today + 1 day", "Date", "2026-10-26", "2026-10-24T22:30:00Z", true)]
    [InlineData("at == date of now + 1 day", "Date", "2026-10-25", "2026-10-24T22:30:00Z", true)]
    public void should_select_calendar_branches_before_rendering(string condition, string type, string at, string instant, bool taken)
    {
        var context = Context(type, $"require {condition}");
        var located = context.SelectedSlices().Single();
        var original = located.Slice.Commands.Single();
        var command = original with { Requirements = [], Produces = [original.Produces[0] with { When = original.Requirements[0].Condition }] };
        var values = command.Properties.Select(property => new SemanticPropertyValue(property.Id, SemanticValue.Text(property.Name == "id" ? "window" : at))).ToImmutableArray();
        var specification = new SemanticSpecification(default, "Calendar", [], [], new(command.Id, values), [], [], [], []) { GivenClock = DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture).UtcDateTime.ToString("O", CultureInfo.InvariantCulture) };
        SemanticProductionSelection.Taken(context.Application, command, specification).Length.ShouldEqual(taken ? 1 : 0);
        var slice = located with { Slice = located.Slice with { Commands = [command] } };
        var code = SemanticStateChangeArtifactRenderer.Render(slice, context).Content;
        code.ShouldContain("TimeZoneInfo.FindSystemTimeZoneById(\"Europe/Berlin\")");
        code.ShouldContain("DateOnly.FromDateTime");
        code.ShouldNotContain("UtcNow");
        code.ShouldNotContain("TimeProvider");
    }

    [Theory]
    [InlineData("Date", "at >= today", "Europe/Berlin", "")]
    [InlineData("BusinessDate optional", "at < date of now + 1 day", "UTC", "\"Europe/Berlin\"")]
    [InlineData("Moment", "require date of at == today", "Europe/Berlin", "\"UTC\"")]
    public void should_admit_only_audited_fixed_calendar_paths(string type, string rule, string applicationZone, string calendar)
    {
        var context = Context(type, rule, applicationZone, calendar);
        var plan = invoice_model.Plan(context.Request.Model);
        Assert.True(plan.Success, string.Join(';', plan.Diagnostics));
    }

    [Theory]
    [InlineData("SemanticClockOperand.Future", "Right.Clock.Future")]
    [InlineData("SemanticClockKind.Future", "Right.Clock.Kind")]
    [InlineData("SemanticClockKind.Now", "Right.Clock.Kind")]
    [InlineData("SemanticConditionOperand.DateOf", "Left.DateOf")]
    [InlineData("SemanticClockKind.Today", "Right.Clock.Kind.Extra")]
    public void should_not_admit_unaudited_or_mismatched_calendar_findings(string member, string suffix)
    {
        var context = Context("Date", "require at == today");
        var command = context.Commands.Values.Single();
        var path = $"Application.Modules[0].Features[0].Slices[0].Commands[0].Requirements[0].Condition.{suffix}";
        var finding = new SemanticUnknownMember(command.Id, "command", member, path, true);
        SemanticCommandClockAdmission.Known(new(EsmVersionStanding.Audited, [finding]), context.Request.Model).UnknownMembers.Single().ShouldEqual(finding);
    }

    static SemanticClockOperand Clock(string expression) => Context("Date", $"at >= {expression}").Commands.Values.Single().Validations.Single().ClockOperand!;

    internal static SemanticApplicationContext Context(string type = "Date", string rule = "at >= today", string applicationZone = "Europe/Berlin", string calendar = "")
    {
        var source = $$"""
            time zone "{{applicationZone}}"
            concept BusinessDate : Date
            concept Moment : DateTime
            module Scheduling
              feature Windows
                slice StateChange Keep
                  command Keep
                    id String identifier
                    at {{type}}
            """ + "\n" + (calendar.Length == 0 ? string.Empty : $"        calendar {calendar}\n") + $$"""
                    validate
                      {{rule}}
                    produces Kept
                      for id
                  event Kept
            """;
        var model = invoice_model.Compile(source);
        var options = new CratisRenderingOptions("InvoiceApp", "Invoices");
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(model).Plan, CratisRendering.CreateProfile("InvoiceApp", options), new(ArtifactRenderScopeKind.Application, model.Application.Id));
        return new(request, options);
    }
}
