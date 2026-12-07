// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticCommandClock;

public class when_executing_fixed_calendars : Specification
{
    [Theory]
    [InlineData("", "", "2026-03-28")]
    [InlineData("Europe/Berlin", "", "2026-03-29")]
    [InlineData("Europe/Berlin", "UTC", "2026-03-28")]
    [InlineData("UTC", "Europe/Berlin", "2026-03-29")]
    public async Task should_resolve_the_fixed_calendar_once_for_validation_and_production(string zone, string calendar, string date)
    {
        var source = Prefix(zone, calendar, "at Date", "at == today", "at == today");
        await AssertAccepted(source, date, "2026-03-28T23:30:00Z");
    }

    [Theory]
    [InlineData("at == today + 1 day", "2026-03-29", "2026-03-28T22:30:00Z")]
    [InlineData("at == date of now + 1 day", "2026-03-30", "2026-03-28T22:30:00Z")]
    [InlineData("at == today + 1 day", "2026-10-26", "2026-10-24T22:30:00Z")]
    [InlineData("at == date of now + 1 day", "2026-10-25", "2026-10-24T22:30:00Z")]
    public async Task should_distinguish_calendar_and_elapsed_days(string rule, string date, string instant) =>
        await AssertAccepted(Prefix("Europe/Berlin", "", "at Date", rule, rule), date, instant);

    [Fact]
    public async Task should_accept_a_due_date_fourteen_days_after_today() =>
        await AssertAccepted(Prefix(string.Empty, string.Empty, "at Date", "at == today + 14 days", "at == today + 14 days"), "2026-04-11", "2026-03-28T10:00:00Z");

    [Fact]
    public async Task should_refuse_a_due_date_that_is_not_fourteen_days_after_today()
    {
        var result = await Execute(Prefix(string.Empty, string.Empty, "at Date", "at == today + 14 days", "at == today + 14 days"), "2026-04-12", "2026-03-28T10:00:00Z");
        Assert.IsType<SemanticRejected>(result).Category.ShouldEqual(SemanticRejectionCategory.Validation);
    }

    [Fact]
    public async Task should_project_an_offset_bearing_datetime_concept() =>
        await AssertAccepted(Prefix("Europe/Berlin", "", "at Moment", "require date of at == today", "date of at == today"), "2026-03-28T18:30:00.0000000-05:00", "2026-03-28T23:30:00Z");

    [Fact]
    public void should_require_an_instant_for_an_explicit_calendar_without_clock_operands()
    {
        var plan = Compile(Prefix("UTC", "Europe/Berlin", "at Date", "require at == at", "at == at"));
        var command = plan.Commands.Values.Single();
        var values = command.Properties.Select(property => new SemanticPropertyValue(property.Id, SemanticValue.Text(property.Name == "id" ? "window" : "2026-03-29")));
        var result = new SemanticEvaluator().Execute(plan, SemanticWorld.Empty, SemanticExecutionRequest.Create(command.Id, [.. values], []));
        Assert.IsType<SemanticRejected>(result).Category.ShouldEqual(SemanticRejectionCategory.Contract);
        new SemanticRuntimeAdmission(plan).Entries.Single(entry => entry.Artifact == command.Id.ToString()).Status.ShouldEqual("supported");
    }

    static async Task AssertAccepted(string source, string at, string instant)
    {
        var result = await Execute(source, at, instant);
        var fact = Assert.IsType<SemanticAccepted>(result).Facts.Single();
        fact.Values.Single().Value.ShouldEqual(SemanticValue.Text(DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture).UtcDateTime.ToString("O", CultureInfo.InvariantCulture)));
    }

    static async Task<SemanticExecutionResult> Execute(string source, string at, string instant)
    {
        var plan = Compile(source);
        var command = plan.Commands.Values.Single();
        var moment = DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture);
        var occurrence = new SemanticCommandOccurrence(moment, "subject", "Name", "user");
        var runtime = SemanticRuntimeHosting.Create(plan, Substitute.For<IAppendSemanticFacts>());
        using var lifetime = (IDisposable)runtime;
        var properties = new Dictionary<string, JsonElement>
        {
            ["id"] = JsonSerializer.SerializeToElement("window"),
            ["at"] = JsonSerializer.SerializeToElement(at)
        };
        return await runtime.Execute(command, properties, new ClaimsPrincipal(), occurrence, true);
    }

    static SemanticExecutionPlan Compile(string source)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("RuntimeCalendars"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "application.play", source);
        var compilation = new SemanticModelCompiler().Compile("RuntimeCalendars", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model);
        Assert.True(plan.Success, string.Join(';', plan.Issues));
        return plan.Plan!;
    }

    static string Prefix(string zone, string calendar, string property, string rule, string condition) =>
        (zone.Length == 0 ? string.Empty : $"time zone \"{zone}\"\n") + $$"""
        concept Moment : DateTime
        module Scheduling
          feature Windows
            slice StateChange Keep
              command Keep
                id String identifier
                {{property}}
        """ + "\n" + (calendar.Length == 0 ? string.Empty : $"        calendar \"{calendar}\"\n") + $$"""
                validate
                  {{rule}}
                produces when {{condition}}
                  Kept
                    for id
                    recordedAt = $context.occurred
              event Kept
                recordedAt DateTime
        """;
}
