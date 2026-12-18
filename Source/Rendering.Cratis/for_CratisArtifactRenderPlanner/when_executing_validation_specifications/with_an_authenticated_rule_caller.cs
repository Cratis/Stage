// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_executing_validation_specifications;

public class with_an_authenticated_rule_caller(with_an_authenticated_rule_caller.context fixture) : IClassFixture<with_an_authenticated_rule_caller.context>
{
    [Fact]
    public void should_decide_the_same_command_by_the_authenticated_subject_not_the_audit_identity()
    {
        Assert.Contains(fixture.Results, result => result.Matches(className: "when_called_by_clerk"));
        Assert.Contains(fixture.Results, result => result.Matches(className: "when_called_by_guest"));
        Assert.All(fixture.Results, result => Assert.Equal("Passed", result.Outcome));
    }

    [Theory]
    [InlineData("AuditIdentityAlone", "when_audit_identity_alone")]
    [InlineData("WithoutCaller", "when_without_caller")]
    public void should_refuse_specifications_without_a_caller(string specification, string className)
    {
        Assert.Contains(fixture.Plan.Refusals, refusal => refusal.Artifact == fixture.Specifications[specification] && refusal.Codes.Contains("STAGE-ESM-011"));
        Assert.DoesNotContain(fixture.Results, result => result.Matches(className: className));
    }

    public class context : a_generated_invoice_application
    {
        public ArtifactRenderPlan Plan { get; private set; } = null!;
        public IReadOnlyDictionary<string, SemanticId> Specifications { get; private set; } = null!;

        protected override string InvoiceSource => """
            eventsource VersionMarker
              identifier String
            concept InvoiceId : String
            module Billing
              feature Receipts
                slice StateChange Receiving
                  command ReceivePayment
                    id InvoiceId identifier
                    amount Int
                    validate
                      amount rule ClerkOnly message "Only the clerk can receive payment"
                        ```csharp
                        return context.CausedBy.Subject == "clerk-1";
                        ```
                    produces PaymentReceived
                      for id
                      amount = amount
                  event PaymentReceived
                    amount Int
                  specification CalledByClerk
                    given caller
                      authenticated
                      claim "sub" = "clerk-1"
                    given identity
                      subject "guest-1"
                      name "Guest"
                      userName "guest"
                    when ReceivePayment
                      id = "one"
                      amount = 5
                    then PaymentReceived
                      for "one"
                      amount = 5
                  specification CalledByGuest
                    given caller
                      authenticated
                      claim "sub" = "guest-1"
                    given identity
                      subject "clerk-1"
                      name "Clerk"
                      userName "clerk"
                    when ReceivePayment
                      id = "one"
                      amount = 5
                    then error "Only the clerk can receive payment"
                  specification AuditIdentityAlone
                    given identity
                      subject "clerk-1"
                      name "Clerk"
                      userName "clerk"
                    when ReceivePayment
                      id = "one"
                      amount = 5
                    then PaymentReceived
                      for "one"
                      amount = 5
                  specification WithoutCaller
                    when ReceivePayment
                      id = "one"
                      amount = 5
                    then PaymentReceived
                      for "one"
                      amount = 5
            """;

        protected override ArtifactRenderPlan CreatePlan()
        {
            var loaded = validation_body_model.Load(InvoiceSource);
            Specifications = loaded.Model.Application.Modules.Single().Features.Single().Slices.Single().Specifications
                .ToDictionary(specification => specification.Name, specification => specification.Id, StringComparer.Ordinal);
            return Plan = opaque_policy_model.Plan(loaded);
        }

        Task Because() => VerifyGeneratedApplication();
    }
}
#endif
