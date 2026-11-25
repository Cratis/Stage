// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Specifications.Commands;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_running_fixed_calendar_commands : Specification
{
    [Theory]
    [InlineData("Date", "today", "2026-03-28", "", "")]
    [InlineData("BusinessDate", "today + 1 day", "2026-03-30", "Europe/Berlin", "")]
    [InlineData("Date", "today - 1 day", "2026-03-28", "Europe/Berlin", "")]
    [InlineData("BusinessDate", "date of now + 1 day", "2026-03-30", "Europe/Berlin", "")]
    [InlineData("Date", "date of now - 1 hour", "2026-03-28", "Europe/Berlin", "")]
    [InlineData("Date", "today", "2026-03-29", "UTC", "Europe/Berlin")]
    [InlineData("Date optional", "today", "2026-03-29", "Europe/Berlin", "")]
    [InlineData("BusinessDate optional", "today", "2026-03-29", "Europe/Berlin", "")]
    public async Task should_match_reference_rules_at_midnight(string type, string clock, string value, string zone, string calendar)
    {
        var plan = Compile(type, $"at == {clock}", value, zone, calendar);
        AssertRulesAgree(plan);
        await AssertExecutorAgrees(plan);
    }

    [Theory]
    [InlineData("require date of at == today", "Moment", "2026-03-28T18:30:00-05:00")]
    [InlineData("require today == date of at", "DateTime", "2026-03-28T23:30:00Z")]
    [InlineData("require at >= today and at < today + 1 day", "Date", "2026-03-29")]
    [InlineData("require at < today or at == today", "BusinessDate", "2026-03-29")]
    public async Task should_match_reference_requirements_and_conditional_productions(string rule, string type, string value)
    {
        var plan = Compile(type, rule, value, "Europe/Berlin");
        AssertRulesAgree(plan);
        var command = plan.Commands.Values.Single();
        var specification = plan.Specifications.Values.Single();
        var clock = SemanticCommandClock.For(plan.Model.Application, command, specification);
        SemanticRuleEvaluation.Condition(command.Requirements.Single().Condition, specification.When!.Values.ToDictionary(value => value.TargetProperty, value => value.Value), clock: clock).ShouldBeTrue();
        await AssertExecutorAgrees(plan);
    }

    [Theory]
    [InlineData("at > today", "A value must be greater than '2026-03-29'.")]
    [InlineData("at > today message \"Choose a later date.\"", "Choose a later date.")]
    [InlineData("at > today severity warning", "A value must be greater than '2026-03-29'.")]
    public void should_preserve_messages_and_severity(string rule, string message)
    {
        var plan = Compile("Date", rule, "2026-03-29", "Europe/Berlin");
        AssertRulesAgree(plan);
        SemanticRuleEvaluation.Failures(plan.Commands.Values.Single(), plan.Specifications.Values.Single(), plan.Model.Application).Single().Message.ShouldEqual(message);
    }

    [Theory]
    [InlineData("Date optional")]
    [InlineData("BusinessDate optional")]
    public void should_allow_absence_only_in_constructed_semantic_inputs(string type)
    {
        var plan = Compile(type, "at >= today", "2026-03-29", "Europe/Berlin");
        var specification = plan.Specifications.Values.Single();
        var at = plan.Commands.Values.Single().Properties.Single(property => property.Name == "at").Id;
        var absent = specification with { When = specification.When! with { Values = [.. specification.When!.Values.Select(value => value.TargetProperty == at ? value with { Value = SemanticValue.Null } : value)] } };
        SemanticRuleEvaluation.Failures(plan.Commands.Values.Single(), absent, plan.Model.Application).ShouldBeEmpty();
        var result = new SemanticEvaluator().Execute(plan, SemanticWorld.Empty, Request(plan, absent));
        result.ShouldBeOfExactType<SemanticAccepted>();
    }

    static async Task AssertExecutorAgrees(SemanticExecutionPlan plan)
    {
        var specification = plan.Specifications.Values.Single();
        var reference = new SemanticSpecificationRunner().Run(plan, specification.Id);
        Assert.True(reference.Passed, string.Join(';', reference.Failures));
        var report = await new SemanticSpecificationExecutor().Run(plan, new([specification.Id]), new() { Clock = new UnexpectedClock() });
        var result = report.Results.Single();
        Assert.True(result.Outcome == SemanticSpecificationOutcome.Passed, $"{result.Outcome}: {result.Unsupported?.Details} {string.Join(';', result.Failures)}");
        result.ExecutionKind.ShouldEqual(reference.Execution.Kind.ToString());
    }

    static void AssertRulesAgree(SemanticExecutionPlan plan)
    {
        var specification = plan.Specifications.Values.Single();
        var failures = SemanticRuleEvaluation.Failures(plan.Commands.Values.Single(), specification, plan.Model.Application).ToArray();
        var reference = new SemanticEvaluator().Execute(plan, SemanticWorld.Empty, Request(plan, specification));
        if (reference is SemanticRejected rejected)
        {
            failures.Select(failure => failure.Message).ShouldEqual(rejected.ValidationFailures.Select(failure => failure.Message));
            failures.Select(failure => failure.Severity).ShouldEqual(rejected.ValidationFailures.Select(failure => failure.Severity));
        }
        else
        {
            reference.ShouldBeOfExactType<SemanticAccepted>();
            failures.All(failure => failure.Severity == SemanticValidationSeverity.Warning).ShouldBeTrue();
        }
    }

    static SemanticExecutionRequest Request(SemanticExecutionPlan plan, SemanticSpecification specification) =>
        SemanticExecutionRequest.Create(plan.Commands.Values.Single().Id, specification.When!.Values, []) with
        { Occurrence = new(SemanticRunContext.OccurrenceOf(specification)!.Value, "caller", "Caller", "caller") };

    internal static SemanticExecutionPlan Compile(string type, string rule, string value, string zone = "", string calendar = "")
    {
        var header = zone.Length == 0 ? string.Empty : $"time zone \"{zone}\"\n";
        var source = header + $$"""
            concept BusinessDate : Date
            concept Moment : DateTime
            module Scheduling
              feature Windows
                slice StateChange Keep
                  command Keep
                    id String identifier
                    at {{type}}
            """ + "\n" + (calendar.Length == 0 ? string.Empty : $"        calendar \"{calendar}\"\n") + $$"""
                    validate
                      {{rule}}
                    produces Kept
                      for id
                      recordedAt = $context.occurred
                  event Kept
                    recordedAt DateTime
                  specification Rule
                    given clock "2026-03-28T23:30:00Z"
                    when Keep
                      id = "window"
                      at = "{{value}}"
                    then Kept
                      recordedAt = "2026-03-28T23:30:00.0000000Z"
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("FixedCalendars"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "application.play", source);
        var compilation = new SemanticModelCompiler().Compile("FixedCalendars", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model);
        Assert.True(plan.Success, string.Join(';', plan.Issues));
        return plan.Plan!;
    }

    sealed class UnexpectedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => throw new InvalidOperationException("A fixed calendar must use the authored command instant.");
    }
}
