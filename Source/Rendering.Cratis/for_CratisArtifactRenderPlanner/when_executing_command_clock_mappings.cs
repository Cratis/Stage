// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_executing_command_clock_mappings : a_generated_application
{
    internal const string Source = """
        module Invoicing
          feature Invoices
            slice StateChange CancelInvoice
              command CancelInvoice
                invoiceId String identifier
                produces RefundRequested
                  for invoiceId
                  requestedAt = $context.occurred
                  refundDueBy = today + 14 days
                  followUpAt = now + 2 hours
                  requestedOn = date of now
              event RefundRequested
                requestedAt DateTime
                refundDueBy Date
                followUpAt DateTime
                requestedOn Date
              specification CancellingAnInvoiceWithARefund
                given clock "2026-10-02T09:00:00.1230000Z"
                when CancelInvoice
                  invoiceId = "INV-000123"
                then RefundRequested
                  requestedAt = "2026-10-02T09:00:00.1230000Z"
                  refundDueBy = "2026-10-16"
                  followUpAt = "2026-10-02T11:00:00.1230000Z"
                  requestedOn = "2026-10-02"
        """;

    protected override ArtifactRenderPlan CreatePlan() => invoice_model.Plan(invoice_model.Compile(Source));

    [Fact]
    async Task should_use_the_receipt_for_the_rendered_refund()
    {
        var build = await Run("clock-mapping-debug.log", "build", "-c", "Debug", "-warnaserror");
        BuildWarnings(build).ShouldEqual(string.Empty);
        var tests = await Run("clock-mapping-tests.log", "test", "-c", "Debug", "--no-build");
        tests.ShouldContain("Passed!");
    }
}
#endif
