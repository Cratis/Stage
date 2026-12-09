// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_running_query_tones : Specification
{
    [Theory]
    [InlineData("ClassifyOpenInvoices")]
    [InlineData("ReclassifyAfterLocalMidnight")]
    [InlineData("AnUnmatchedRowHasNoToneOrWords")]
    public async Task should_pass_the_query_tone_specification_with_the_given_clock_and_zone(string name)
    {
        var plan = Compile();
        var specification = plan.Specifications.Values.Single(candidate => candidate.Name == name);

        SemanticSpecificationAdmission.Check(plan, specification).ShouldBeNull();
        var report = await new SemanticSpecificationExecutor().Run(plan, new([specification.Id]), new());

        report.Results.Single().Outcome.ShouldEqual(SemanticSpecificationOutcome.Passed);
    }

    [Fact]
    public async Task should_fail_when_the_expected_tone_differs()
    {
        var plan = Compile(source => source.Replace("dueStateTone = \"danger\"\n          result\n            number = \"today\"", "dueStateTone = \"success\"\n          result\n            number = \"today\"", StringComparison.Ordinal));
        var specification = plan.Specifications.Values.Single(candidate => candidate.Name == "ClassifyOpenInvoices");

        var report = await new SemanticSpecificationExecutor().Run(plan, new([specification.Id]), new());

        report.Results.Single().Outcome.ShouldEqual(SemanticSpecificationOutcome.Failed);
    }

    static SemanticExecutionPlan Compile(Func<string, string>? change = null)
    {
        var source = """
            module Billing
              feature Invoices
                slice StateView OpenInvoices
                  readmodel InvoiceSummary
                    number String key
                    dueDate Date optional
                  query ListOpenInvoices => observable InvoiceSummary[]
                    tone dueState
                      danger "Overdue" when dueDate < today
                      warning "Due today" when dueDate < today + 1 days
                      otherwise success "Not due"
                  query ListInvoicesWithoutFallback => InvoiceSummary[]
                    tone dueState
                      danger "Overdue" when dueDate < today
                  specification ClassifyOpenInvoices
                    given clock "2026-11-14T10:00:00Z"
                    given time zone "Europe/Oslo"
                    given readmodel InvoiceSummary
                      number = "past"
                      dueDate = "2026-11-13"
                    given readmodel InvoiceSummary
                      number = "today"
                      dueDate = "2026-11-14"
                    given readmodel InvoiceSummary
                      number = "future"
                      dueDate = "2026-11-15"
                    then query ListOpenInvoices
                      result
                        number = "past"
                        dueState = "Overdue"
                        dueStateTone = "danger"
                      result
                        number = "today"
                        dueState = "Due today"
                        dueStateTone = "warning"
                      result
                        number = "future"
                        dueState = "Not due"
                        dueStateTone = "success"
                  specification ReclassifyAfterLocalMidnight
                    given clock "2026-11-14T23:30:00Z"
                    given time zone "Europe/Oslo"
                    given readmodel InvoiceSummary
                      number = "yesterday"
                      dueDate = "2026-11-14"
                    then query ListOpenInvoices
                      result
                        number = "yesterday"
                        dueState = "Overdue"
                        dueStateTone = "danger"
                  specification AnUnmatchedRowHasNoToneOrWords
                    given clock "2026-11-14T10:00:00Z"
                    given time zone "Europe/Oslo"
                    given readmodel InvoiceSummary
                      number = "future"
                      dueDate = "2026-11-15"
                    given readmodel InvoiceSummary
                      number = "unknown"
                      dueDate = null
                    then query ListInvoicesWithoutFallback
                      result
                        number = "future"
                        dueState = null
                        dueStateTone = null
                      result
                        number = "unknown"
                        dueState = null
                        dueStateTone = null
            """;
        source = change?.Invoke(source) ?? source;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("QueryTones"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "application.play", source);
        var compilation = new SemanticModelCompiler().Compile("QueryTones", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model);
        Assert.True(plan.Success, string.Join(';', plan.Issues));
        return plan.Plan!;
    }
}
