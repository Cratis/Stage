// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

/// <summary>
/// Verifies that ambiguous constraint histories and role claims never produce misleading artifacts.
/// </summary>
public class when_rejecting_constraint_and_role_mismatches
{
    [Fact]
    public void should_reject_multiple_constrained_events_in_one_command()
    {
        var source = ConstrainedInvoice().Replace("        produces InvoiceIssued\n          for streamReference\n          description = description",
            "        produces InvoiceIssued\n          for streamReference\n          description = description\n        produces InvoiceIssued\n          for streamReference\n          description = description",
            StringComparison.Ordinal);
        var plan = invoice_model.Plan(invoice_model.Compile(source));
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-014" && diagnostic.Message.Contains("multiple claims", StringComparison.Ordinal));
        Assert.Empty(plan.Artifacts);
    }

    [Fact]
    public void should_reject_givens_that_collide_before_the_command()
    {
        var source = ConstrainedInvoice().Replace(
            "      specification IssuingSecondInvoice\n",
            """
                  specification DuplicatedHistory
                    given InvoiceIssued
                      for "invoice-one"
                      description = "First payload"
                    given InvoiceIssued
                      for "invoice-two"
                      description = "First payload"
                    when IssueInvoice
                      description = "Other payload"
                      streamReference = "invoice-three"
                    then InvoiceIssued
                      description = "Other payload"
                  specification IssuingSecondInvoice
            """ + "\n",
            StringComparison.Ordinal);
        var plan = invoice_model.Plan(invoice_model.Compile(source));
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-011" && diagnostic.Message.Contains("Given events violate", StringComparison.Ordinal));
        Assert.True(plan.Success);
        Assert.DoesNotContain(plan.Artifacts, artifact => artifact.Sources.Contains(plan.Refusals.Single().Artifact));
    }

    [Fact]
    public void should_refuse_unique_occurrences_that_collide_on_the_effective_given_source()
    {
        var source = invoice_model.Source("String", invoice_model.TextSource, invoice_model.OtherTextSource)
            .Replace("      event InvoiceIssued\n", "      constraint OneInvoicePerStream\n        unique event InvoiceIssued\n      event InvoiceIssued\n", StringComparison.Ordinal)
            .Replace(
                "      specification IssuingSecondInvoice\n",
                """
                      specification DuplicatedHistory
                        given InvoiceIssued
                          for "invoice-one"
                          description = "Original invoice"
                        given InvoiceIssued
                          description = "Earlier duplicate"
                        when IssueInvoice
                          description = "New invoice"
                          streamReference = "invoice-one"
                        then error "Constraint 'OneInvoicePerStream' is violated: the event source already has the constrained event."
                      specification IssuingSecondInvoice
                """ + "\n",
                StringComparison.Ordinal);
        AssertConstraintScenario(source, "DuplicatedHistory", admitted: false);
    }

    [Theory]
    [InlineData("second", false, true, false)]
    [InlineData("first", false, true, true)]
    [InlineData("second", true, true, true)]
    [InlineData("second", false, false, true)]
    public void should_preserve_constraint_history_across_selected_destinations(string invoiceSource, bool explicitGiven, bool constrained, bool admitted)
    {
        var givenSource = explicitGiven ? "          for \"first\"\n" : string.Empty;
        var constraint = constrained ? "      constraint OneInvoicePerStream\n        unique event InvoiceIssued\n" : string.Empty;
        var expectation = constrained && !explicitGiven
            ? "        then error \"Constraint 'OneInvoicePerStream' is violated: the event source already has the constrained event.\""
            : "        then InvoiceReviewed\n          description = \"Current invoice\"\n        then InvoiceIssued\n          description = \"Current invoice\"";
        var source = $$"""
            module Billing
              feature Invoices
                slice StateChange IssueInvoice
                  command IssueInvoice
                    reviewSource String identifier
                    invoiceSource String
                    description String
                    produces InvoiceReviewed
                      for reviewSource
                      description = description
                    produces InvoiceIssued
                      for invoiceSource
                      description = description
            {{constraint}}      event InvoiceReviewed
                    description String
                  event InvoiceIssued
                    description String
                  specification IssuingInvoice
                    given InvoiceIssued
            {{givenSource}}          description = "Earlier invoice"
                    when IssueInvoice
                      reviewSource = "first"
                      invoiceSource = "{{invoiceSource}}"
                      description = "Current invoice"
            {{expectation}}
            """;
        AssertConstraintScenario(source, "IssuingInvoice", admitted);
    }

    static void AssertConstraintScenario(string source, string name, bool admitted)
    {
        var model = invoice_model.Compile(source);
        var specification = SemanticVersionFeatures.Slices(model.Application).SelectMany(slice => slice.Specifications).Single(candidate => candidate.Name == name);
        var plan = invoice_model.Plan(model);
        Assert.True(plan.Success, string.Join('\n', plan.Diagnostics));
        if (admitted)
        {
            Assert.DoesNotContain(plan.Refusals, refusal => refusal.Artifact == specification.Id);
            Assert.Contains(plan.Artifacts, artifact => artifact.Sources.Contains(specification.Id));
        }
        else
        {
            Assert.Contains(plan.Refusals, refusal => refusal.Artifact == specification.Id && refusal.Codes.Contains("STAGE-ESM-011"));
            Assert.DoesNotContain(plan.Artifacts, artifact => artifact.Sources.Contains(specification.Id));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void should_reject_role_uri_as_a_policy_claim(bool uppercase)
    {
        var uri = uppercase ? ClaimTypes.Role.ToUpperInvariant() : ClaimTypes.Role;
        var source = when_rendering_portable_authorization.Source.Replace("claim \"department\" matches \"Sales\"", $"claim \"{uri}\" matches \"Sales\"", StringComparison.Ordinal);
        var plan = invoice_model.Plan(invoice_model.Compile(source));
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-015" && diagnostic.Message.Contains("role claim URI", StringComparison.Ordinal));
        Assert.Empty(plan.Artifacts);
    }

    [Fact]
    public void should_reject_role_uri_in_a_caller_fixture()
    {
        var source = when_rendering_portable_authorization.Source.Replace(
            "    slice StateView Lookup",
            IndentTwo("""
                specification RoleClaimFixture
                  given caller
                    authenticated
                    claim "http://schemas.microsoft.com/ws/2008/06/identity/claims/role" = "Staff"
                  when IssueInvoice
                    invoiceId = "invoice-one"
                    description = "North"
                  then denied
                slice StateView Lookup
            """),
            StringComparison.Ordinal).Replace("\n      slice StateView Lookup", "\n    slice StateView Lookup", StringComparison.Ordinal);
        var plan = invoice_model.Plan(invoice_model.Compile(source));
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-011" && diagnostic.Message.Contains("role claim URI", StringComparison.Ordinal));
        Assert.True(plan.Success);
        Assert.DoesNotContain(plan.Artifacts, artifact => artifact.Sources.Contains(plan.Refusals.Single().Artifact));
    }

    static string ConstrainedInvoice() => invoice_model.Source("String", invoice_model.TextSource, invoice_model.OtherTextSource)
        .Replace(
            "      event InvoiceIssued\n",
            """
                  constraint UniqueDescription
                    unique description on InvoiceIssued
                  event InvoiceIssued
            """ + "\n",
            StringComparison.Ordinal);

    static string IndentTwo(string text) => "  " + text.Replace("\n", "\n  ", StringComparison.Ordinal);
}
