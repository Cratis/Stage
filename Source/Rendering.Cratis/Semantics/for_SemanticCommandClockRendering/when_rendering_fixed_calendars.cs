// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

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
        var code = SemanticCommandClockRendering.Operand(Clock(clock), "receipt", "Europe/Berlin");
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
    public void should_project_concept_properties_in_command_conditions()
    {
        var context = Context("Moment", "require date of at == today");
        var command = context.Commands.Values.Single();
        var code = SemanticConditionRendering.Render(command.Requirements.Single().Condition, new(command.Properties, "command", context, Clock: "receipt", Calendar: "Europe/Berlin"));
        code.ShouldContain("command.At.Value");
        code.ShouldContain("DateOnly.FromDateTime");
        code.ShouldContain("TimeZoneInfo.ConvertTime");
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
