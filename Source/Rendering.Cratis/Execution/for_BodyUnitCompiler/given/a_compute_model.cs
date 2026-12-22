// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis.Execution.for_BodyUnitCompiler.given;

internal static class a_compute_model
{
    internal static string Source(string body, bool next = false) => $$"""
        concept Status : Enum
          low = 2
          high = 7
        module Billing
          feature Invoices
            slice StateChange RecordScoreSlice
              command RecordScore
                invoiceId Uuid identifier
                score Int
                produces InvoiceScored
                  for invoiceId
                  score = score
              event InvoiceScored
                score Int
            slice StateChange TagInvoiceSlice
              command TagInvoice
                invoiceId Uuid identifier
                produces InvoiceTagged
                  for invoiceId
              event InvoiceTagged
            slice StateView InvoiceView
              readmodel Invoice
                invoiceId Uuid key
                score Int
              projection InvoiceProjection => Invoice
                no automap
                from InvoiceScored
                  score = score
        workflow Collect
          for Invoice
          trigger Scored on InvoiceScored
            -> Risk
          compute Risk
            returns
              score Int
              note String optional
              status Status
            ```csharp
            {{body}}
            ```
            {{(next ? "next -> Tag" : "High -> Tag\n    low -> Skip")}}
          action Tag invokes TagInvoice
          {{(next ? string.Empty : "action Skip invokes TagInvoice")}}
        """;
}
