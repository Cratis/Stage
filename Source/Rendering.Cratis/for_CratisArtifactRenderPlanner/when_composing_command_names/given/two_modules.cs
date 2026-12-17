// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_composing_command_names.given;

public static class two_modules
{
    public static string Source(string secondCommand) => $$"""
        module Billing
          feature Invoicing
            slice StateChange IssueInvoice
              command Issue
                description String
                streamReference String identifier
                produces InvoiceIssued
                  for streamReference
                  description = description
              event InvoiceIssued
                description String
        module Shipping
          feature Orders
            slice StateChange IssueOrder
              command {{secondCommand}}
                description String
                streamReference String identifier
                produces OrderIssued
                  for streamReference
                  description = description
              event OrderIssued
                description String
        """;
}
