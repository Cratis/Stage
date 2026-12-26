// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Specifications.Commands.for_SemanticPolicyEvaluator;

// Each line keeps its own mapping (GHSA-34cg-9xxg-rxwc): using the first for both would never look at the second account.
public class when_two_authorize_lines_map_the_same_input : Specification
{
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void should_read_the_account_each_line_names(bool fromOpen, bool toOpen, bool allowed) => Allows(fromOpen, toOpen).ShouldEqual(allowed);

    static bool Allows(bool fromOpen, bool toOpen)
    {
        var source = $$"""
            concept AccountId : String
            policy AccountOpen
              account AccountId
              reads Account as recorded by account
              require recorded.open == true
            module Banking
              feature Transfers
                slice StateChange Transferring
                  command TransferMoney
                    fromAccount AccountId identifier
                    toAccount AccountId
                    authorize AccountOpen
                      account = fromAccount
                    authorize AccountOpen
                      account = toAccount
                    produces MoneyTransferred
                      for fromAccount
                      toAccount = toAccount
                  event MoneyTransferred
                    toAccount AccountId
                  specification BothAccountsAreOpen
                    given caller
                      authenticated
                    given readmodel Account
                      accountId = "from"
                      open = {{Text(fromOpen)}}
                    given readmodel Account
                      accountId = "to"
                      open = {{Text(toOpen)}}
                    when TransferMoney
                      fromAccount = "from"
                      toAccount = "to"
                    then MoneyTransferred
                      for "from"
                      toAccount = "to"
                slice StateView Accounts
                  readmodel Account
                    accountId AccountId key
                    open Bool
                  event AccountOpened
                    open Bool
                  projection BuildAccount => Account
                    from AccountOpened
                      accountId = $eventSourceId
                      open = open
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Banking"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("transfers"), "transfers", "Transfers.play", source);
        var compilation = new SemanticModelCompiler().Compile("Banking", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics.Select(diagnostic => $"{diagnostic.Code} {diagnostic.Message}")));
        var plan = SemanticExecutionPlan.Compile(compilation.Value!.Model).Plan!;
        var specification = plan.Specifications.Values.Single();
        var command = plan.Commands.Values.Single();

        return SemanticPolicyEvaluator.Allows(
            command.Authorization,
            plan,
            specification.GivenCaller,
            SemanticPolicyEvaluator.Principal(specification.GivenCaller!),
            command,
            specification,
            readModel => specification.GivenReadModels.Where(given => given.ReadModel == readModel).Select(given => new SemanticReadModelInstance(given.ReadModel, given.Key, given.Values)));
    }

    static string Text(bool value) => value ? "true" : "false";
}
