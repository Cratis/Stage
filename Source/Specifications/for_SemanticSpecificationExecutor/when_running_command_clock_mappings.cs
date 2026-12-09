// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Specifications.Commands;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_running_command_clock_mappings : Specification
{
    [Theory]
    [InlineData("Refund", "2026-10-02T09:00:00Z", "2026-10-16")]
    [InlineData("MissingClock", null, null)]
    [InlineData("Overflow", "9999-12-30T09:00:00Z", null)]
    public async Task should_agree_with_the_reference(string name, string? instant, string? dueDate)
    {
        var scenario = instant is null ? string.Empty : $"given clock \"{instant}\"";
        var outcome = dueDate is not null ? $"""
            then RefundRequested
                        requestedAt = "{instant}"
                        refundDueBy = "{dueDate}"
            """ : $"then error \"{(instant is null ? SemanticUtcNow.MissingOccurrence : "A clock mapping result is outside the supported date range.")}\"";
        var source = $$"""
            module Invoicing
              feature Invoices
                slice StateChange CancelInvoice
                  command CancelInvoice
                    invoiceId String identifier
                    reason String
                    refund Bool
                    validate
                      reason not empty
                    produces when refund == true
                      RefundRequested
                        for invoiceId
                        requestedAt = $context.occurred
                        refundDueBy = today + 14 days
                  event RefundRequested
                    requestedAt DateTime
                    refundDueBy Date
                  specification {{name}}
                    {{scenario}}
                    when CancelInvoice
                      invoiceId = "INV-000123"
                      reason = "Duplicate"
                      refund = true
                    {{outcome}}
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Invoicing"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "application.play", source);
        var compilation = new SemanticModelCompiler().Compile("Invoicing", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model).Plan!;
        var specification = plan.Specifications.Values.Single();
        var reference = new SemanticSpecificationRunner().Run(plan, specification.Id);
        Assert.True(reference.Passed, string.Join(';', reference.Failures));
        var report = await new SemanticSpecificationExecutor().Run(plan, new([specification.Id]), new() { Clock = new UnexpectedClock() });
        var result = report.Results.Single();
        Assert.True(result.Outcome == SemanticSpecificationOutcome.Passed, $"{result.Outcome}: {result.Unsupported?.Details} {string.Join(';', result.Failures)}");
        result.ExecutionKind.ShouldEqual(reference.Execution.Kind.ToString());
        if (dueDate is null) result.Trace!.RejectionCategory.ShouldEqual(nameof(SemanticRejectionCategory.Contract));
    }

    sealed class UnexpectedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => throw new InvalidOperationException("The options clock must not supply a command occurrence.");
    }
}
