// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_a_caller_identity_specification_cannot_agree_with_the_reference
{
    const string Caller = "given caller\n  authenticated\n";
    const string Identity = "given identity\n  subject \"subject-1\"\n  name \"Name\"\n  userName \"user-1\"\n";

    [Theory]
    [InlineData("", Caller, "it needs 'given identity'")]
    [InlineData("", Identity, "add 'given caller' with 'authenticated'")]
    [InlineData("", "given caller\n  anonymous\n" + Identity, "add 'given caller' with 'authenticated'")]
    [InlineData("", Caller + "  claim \"sub\" = \"other\"\n" + Identity, "different values for the 'sub' claim")]
    [InlineData("", Caller + "  claim \"preferred_username\" = \"other\"\n" + Identity, "different values for the 'preferred_username' claim")]
    [InlineData("require claim \"sub\"", Caller + Identity, "could change the authorization decision")]
    [InlineData("require role \"Buyer\" or authenticated", Caller + "  role \"Buyer\"\n" + Identity, null)]
    public void should_refuse_only_what_the_generated_application_would_decide_differently(string requirement, string fixtures, string? reason)
    {
        var policy = requirement.Length == 0 ? "require authenticated" : requirement;
        var specification = string.Concat(fixtures.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => $"        {line}\n"));
        var source = $"""
            policy Requester
              {policy}

            module Purchasing
              feature Requests
                slice StateChange RequestPurchase
                  command RequestPurchase
                    id String identifier
                    authorize Requester
                    produces PurchaseRequested
                      for id
                      requestedBy = $identity.id
                  event PurchaseRequested
                    requestedBy String
                  specification Recording
            {specification}        when RequestPurchase
                      id = "request-1"
                    then PurchaseRequested
                      requestedBy = "subject-1"

            """;

        var refusals = invoice_model.Plan(invoice_model.Compile(source)).Diagnostics
            .Where(diagnostic => diagnostic.Code == "STAGE-ESM-011").Select(diagnostic => diagnostic.Message).ToArray();

        if (reason is null) Assert.Empty(refusals);
        else Assert.Contains(refusals, message => message.Contains(reason, StringComparison.Ordinal));
    }
}
