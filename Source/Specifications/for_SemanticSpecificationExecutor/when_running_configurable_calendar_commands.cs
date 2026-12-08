// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Specifications.Commands;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_running_configurable_calendar_commands
{
    [Theory]
    [InlineData("", "", "2026-03-29")]
    [InlineData("UTC", "", "2026-03-28")]
    [InlineData("Europe/Berlin", "UTC", "2026-03-28")]
    public Task should_use_the_literal_calendar_then_the_pin_then_the_default(string pin, string literal, string date)
    {
        var plan = Compile(pin, literal, date, $$"""
            when Keep
              id = "window"
              at = "{{date}}"
            """);
        AssertRulesAgree(plan);
        return AssertExecutorAgrees(plan);
    }

    [Fact]
    public Task should_keep_the_pin_when_a_reaction_invokes_a_command() =>
        AssertExecutorAgrees(Compile(
            "UTC",
            "",
            "2026-03-28",
            """
            when append Started
              for "window"
            """,
            """
            command Start
              id String identifier
              produces Started
                for id
            event Started
            reaction StartKeeping
              when Started
                invokes Keep
                  id = "window"
                  at = "2026-03-28"
            """));

    static void AssertRulesAgree(SemanticExecutionPlan plan)
    {
        var specification = plan.Specifications.Values.Single();
        var command = plan.Commands.Values.Single();
        var request = SemanticExecutionRequest.Create(command.Id, specification.When!.Values, []) with
        {
            Occurrence = new(SemanticRunContext.OccurrenceOf(specification)!.Value, "caller", "Caller", "caller"),
            ScenarioTimeZone = specification.GivenTimeZone
        };
        new SemanticEvaluator().Execute(plan, SemanticWorld.Empty, request).ShouldBeOfExactType<SemanticAccepted>();
        SemanticRuleEvaluation.Failures(command, specification, plan.Model.Application).ShouldBeEmpty();
    }

    static async Task AssertExecutorAgrees(SemanticExecutionPlan plan)
    {
        var specification = plan.Specifications.Values.Single();
        var reference = new SemanticSpecificationRunner().Run(plan, specification.Id);
        Assert.True(reference.Passed, string.Join(';', reference.Failures));
        var report = await new SemanticSpecificationExecutor().Run(plan, new([specification.Id]), new());
        var result = report.Results.Single();
        Assert.True(result.Outcome == SemanticSpecificationOutcome.Passed, $"{result.Outcome}: {result.Unsupported?.Details} {string.Join(';', result.Failures)}");
        result.ExecutionKind.ShouldEqual(reference.Execution.Kind.ToString());
    }

    static SemanticExecutionPlan Compile(string pin, string literal, string date, string action, string reaction = "")
    {
        var calendar = literal.Length == 0 ? string.Empty : $"        calendar \"{literal}\"\n";
        var givenZone = pin.Length == 0 ? string.Empty : $"        given time zone \"{pin}\"\n";
        var sliceKind = reaction.Length == 0 ? "StateChange" : "Automation";
        var source = $$"""
            time zone configurable default "Europe/Berlin"
            module Scheduling
              feature Windows
                slice {{sliceKind}} Keep
                  command Keep
                    id String identifier
                    at Date
            {{calendar}}        validate
                      at == today
                    produces when at == today
                      Kept
                        for id
                        date = at
                  event Kept
                    date Date
            {{Indent(reaction, "      ")}}
                  specification Rule
                    given clock "2026-03-28T23:30:00Z"
            {{givenZone}}{{Indent(action, "        ")}}
                    then Kept
                      date = "{{date}}"
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("ConfigurableCalendar"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "application.play", source);
        var compilation = new SemanticModelCompiler().Compile("ConfigurableCalendar", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model);
        Assert.True(plan.Success, string.Join(';', plan.Issues));
        return plan.Plan!;
    }

    static string Indent(string source, string indentation) => string.Join('\n', source.Split('\n').Select(line => indentation + line));
}
