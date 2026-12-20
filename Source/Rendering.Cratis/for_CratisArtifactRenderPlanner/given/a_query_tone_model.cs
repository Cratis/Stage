// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;

public static class a_query_tone_model
{
    public const string Source = """
        time zone "Europe/Oslo"
        module Billing
          feature Invoicing
            slice StateChange Issue
              command IssueInvoice
                number String identifier
                dueDate Date
                produces InvoiceIssued
                  for number
                  number = number
                  dueDate = dueDate
              event InvoiceIssued
                number String
                dueDate Date
            slice StateView Lookup
              readmodel InvoiceSummary
                number String key
                dueDate Date
                status String
              query ListOpenInvoices => InvoiceSummary[]
                tone dueState
                  danger "Overdue" when dueDate < today
                  warning "Due today" when dueDate < today + 1 days
                  otherwise success "Not due"
              query WatchOpenInvoices => observable InvoiceSummary[]
                tone dueState
                  danger "Overdue" when dueDate < today
              query ListByStatus => InvoiceSummary[]
                tone standing
                  danger "Stuck" when status == "stuck"
              projection InvoiceSummaryProjection => InvoiceSummary
                from InvoiceIssued key number
                  number = number
                  dueDate = dueDate
                  status = "stuck"
        """;
}
