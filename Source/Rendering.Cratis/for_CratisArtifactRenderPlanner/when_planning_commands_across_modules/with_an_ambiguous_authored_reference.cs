// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_commands_across_modules;

public class with_an_ambiguous_authored_reference : two_modules_declaring_commands
{
    // Both commands sit in the module the overview screen is declared in, and neither in its slice or feature.
    const string Authored = """
        module Billing
          feature Invoicing
            slice StateChange IssueInvoice
              command Issue
                invoiceId Uuid identifier
                description String
                produces InvoiceIssued
                  for invoiceId
                  description = description
              event InvoiceIssued
                description String
          feature Refunds
            slice StateChange IssueRefund
              command Issue
                refundId Uuid identifier
                reason String
                produces RefundIssued
                  for refundId
                  reason = reason
              event RefundIssued
                reason String
          feature Overview
            slice StateView Dashboard
              readmodel InvoiceRow
                id Uuid key
                description String
              query AllInvoices => InvoiceRow[]
              screen Dashboard
                title "Dashboard"
                action Issue for screen
        """;

    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = PlanAuthored(Authored);

    [Fact] void should_not_be_publishable() => _plan.Success.ShouldBeFalse();
    [Fact] void should_refuse_the_ambiguous_reference() => _plan.Diagnostics.Any(diagnostic => diagnostic.Code == "STAGE-SCREEN-008" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Message.Contains("'Issue'", StringComparison.Ordinal)).ShouldBeTrue();
    [Fact] void should_not_publish_shared_ui() => _plan.Artifacts.Any(artifact => artifact.RelativePath == "src/bindings.ts").ShouldBeFalse();
}
#endif
