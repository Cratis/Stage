// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_running_fixed_calendar_conditions : Specification
{
    [Theory]
    [InlineData("at == today", "Date", "2026-03-29", true)]
    [InlineData("today != at", "Date", "2026-03-29", false)]
    [InlineData("at > today", "Date", "2026-03-30", true)]
    [InlineData("today >= at", "Date", "2026-03-30", false)]
    [InlineData("today < at", "Date", "2026-03-30", true)]
    [InlineData("at <= today", "Date", "2026-03-29", true)]
    [InlineData("date of at == today", "DateTime", "2026-03-28T18:30:00-05:00", true)]
    [InlineData("today == date of at", "DateTime", "2026-03-28T22:30:00Z", false)]
    [InlineData("at >= today and at < today + 1 day", "Date", "2026-03-29", true)]
    [InlineData("at < today or at >= today + 1 day", "Date", "2026-03-29", false)]
    [InlineData("at == date of now + 1 day", "Date", "2026-03-30", true)]
    [InlineData("at == date of now - 1 hour", "Date", "2026-03-28", true)]
    public async Task should_choose_the_same_branch_as_the_reference(string condition, string type, string at, bool taken)
    {
        var source = $$"""
            time zone "Europe/Berlin"
            module Scheduling
              feature Windows
                slice StateChange Keep
                  command Keep
                    id String identifier
                    at {{type}}
                    produces when {{condition}}
                      Kept
                        for id
                        recordedAt = $context.occurred
                  event Kept
                    recordedAt DateTime
                  specification Branch
                    given clock "2026-03-28T23:30:00Z"
                    when Keep
                      id = "window"
                      at = "{{at}}"
            """ + "\n" + (taken ? "        then Kept\n          recordedAt = \"2026-03-28T23:30:00.0000000Z\"" : "        then no events");
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("CalendarBranches"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "application.play", source);
        var compilation = new SemanticModelCompiler().Compile("CalendarBranches", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model).Plan!;
        var specification = plan.Specifications.Values.Single();
        var reference = new SemanticSpecificationRunner().Run(plan, specification.Id);
        Assert.True(reference.Passed, string.Join(';', reference.Failures));
        var report = await new SemanticSpecificationExecutor().Run(plan, new([specification.Id]), new() { Clock = new UnexpectedClock() });
        var result = report.Results.Single();
        Assert.True(result.Outcome == SemanticSpecificationOutcome.Passed, $"{result.Outcome}: {result.Unsupported?.Details} {string.Join(';', result.Failures)}");
        result.ExecutionKind.ShouldEqual(reference.Execution.Kind.ToString());
    }

    sealed class UnexpectedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => throw new InvalidOperationException("A fixed calendar must use the authored command instant.");
    }
}
