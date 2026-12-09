// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Xunit;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_a_context_calendar_has_no_given_time_zone
{
    [Fact]
    public async Task should_report_a_contract_rejection_instead_of_using_the_application_zone()
    {
        const string source = """
            time zone "UTC"
            context
              billingZone time zone
            module Scheduling
              feature Windows
                slice StateChange Keep
                  command Keep
                    id String identifier
                    calendar from $context.billingZone
                    produces Kept
                      for id
                  event Kept
                  specification MissingZone
                    given clock "2026-03-10T12:00:00Z"
                    when Keep
                      id = "window"
                    then error "Command 'Keep' reads its calendar from $context.billingZone, and the execution request supplies none."
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("MissingContextCalendar"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "application.play", source);
        var compilation = new SemanticModelCompiler().Compile("MissingContextCalendar", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var compiled = SemanticExecutionPlan.Compile(compilation.Value.Model);
        Assert.True(compiled.Success, string.Join(';', compiled.Issues));
        var plan = compiled.Plan!;

        var report = await new SemanticSpecificationExecutor().Run(plan, new([plan.Specifications.Values.Single().Id]), new());
        var result = report.Results.Single();
        result.Outcome.ShouldEqual(SemanticSpecificationOutcome.Passed);
        result.Trace!.RejectionCategory.ShouldEqual(nameof(SemanticRejectionCategory.Contract));
    }
}
