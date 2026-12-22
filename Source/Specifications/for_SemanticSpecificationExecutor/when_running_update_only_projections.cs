// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Contracts.Specifications.Semantic;
using Xunit;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_running_update_only_projections
{
    const string Source = """
        module Billing
          feature Invoices
            slice StateChange WriteInvoices
              command IssueInvoice
                invoiceId String identifier
                label String
                produces InvoiceIssued
                  for invoiceId
                  invoiceId = invoiceId
                  label = label
              event InvoiceIssued
                invoiceId String
                label String
            slice StateChange RenameInvoice
              command RenameInvoice
                invoiceId String identifier
                label String
                produces InvoiceRenamed
                  for invoiceId
                  invoiceId = invoiceId
                  label = label
              event InvoiceRenamed
                invoiceId String
                label String
            slice StateView BrowseInvoices
              readmodel InvoiceSummary
                invoiceId String key
                label String
              projection Invoices => InvoiceSummary
                from InvoiceIssued key invoiceId
                  label = label
                from InvoiceRenamed key invoiceId update only
                  label = label
              specification MissingRow
                when append InvoiceRenamed
                  for "transport"
                  invoiceId = "absent"
                  label = "ignored"
                then no readmodel InvoiceSummary for "absent"
              specification NoBackfill
                given InvoiceRenamed
                  for "early-update"
                  invoiceId = "existing"
                  label = "not backfilled"
                when append InvoiceIssued
                  for "creation"
                  invoiceId = "existing"
                  label = "original"
                then readmodel InvoiceSummary
                  invoiceId = "existing"
                  label = "original"
              specification ExistingRow
                given InvoiceIssued
                  for "creation"
                  invoiceId = "existing"
                  label = "original"
                when append InvoiceRenamed
                  for "different-source"
                  invoiceId = "existing"
                  label = "updated"
                then readmodel InvoiceSummary
                  invoiceId = "existing"
                  label = "updated"
        """;

    [Fact]
    public async Task should_only_apply_updates_whose_payload_key_already_resolves_to_a_row()
    {
        var plan = when_running_property_keyed_removal_only_projections.Compile(Source);

        var run = await new SemanticSpecificationExecutor().Run(plan, new([]), new());

        Assert.Equal(3, run.Results.Count);
        Assert.All(run.Results, result => Assert.True(result.Outcome == SemanticSpecificationOutcome.Passed,
            $"{result.Outcome}: {result.Unsupported?.Details} {string.Join(';', result.Failures)}"));
    }
}
