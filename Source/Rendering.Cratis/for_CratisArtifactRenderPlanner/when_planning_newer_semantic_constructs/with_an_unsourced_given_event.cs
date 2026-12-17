// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_newer_semantic_constructs.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_newer_semantic_constructs;

public class with_an_unsourced_given_event : an_invoice_model
{
    void Because() => Plan(Invoices.Replace(
        "when IssueInvoice\n          description = \"First payload\"",
        "given InvoiceIssued\n          description = \"Prior payload\"\n        when IssueInvoice\n          description = \"First payload\"",
        StringComparison.Ordinal));

    [Fact] void should_admit_the_unobserved_destination() => ErrorCodes.ShouldBeEmpty();
    [Fact] void should_place_the_given_on_the_event_source_of_the_command_under_test() => Artifact("when_issuing_first_invoice.cs").ShouldContain("_scenario.Given.ForEventSource(_streamReference).Events(new InvoiceIssued(\"Prior payload\"));");
}
