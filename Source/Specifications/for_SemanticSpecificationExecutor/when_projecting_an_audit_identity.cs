// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Xunit;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_projecting_an_audit_identity
{
    const string Source = """
        module Registry
          feature Registration
            slice StateChange Register
              command Register
                id String identifier
                produces Registered
                  for id
              event Registered
              specification Registers
                given caller
                  authenticated
                  id "authorization-subject"
                given identity
                  subject "audit-subject"
                  name "Audit Clerk"
                when Register id = "entry"
                then Registered
                  for "entry"
                then readmodel Entry
                  id = "entry"
                  actor = "audit-subject:Audit Clerk:"
              specification RegistersWithClockedHistory
                given clock "2026-03-28T23:30:00Z"
                given identity
                  subject "audit-subject"
                  name "Audit Clerk"
                given Registered
                  for "previous-entry"
                when Register id = "new-entry"
                then Registered
                  for "new-entry"
                then readmodel Entry
                  id = "previous-entry"
                  actor = "specification:specification:specification"
                then readmodel Entry
                  id = "new-entry"
                  actor = "audit-subject:Audit Clerk:"
            slice StateView Entries
              readmodel Entry
                id String key
                actor String
              projection Entries => Entry
                no automap
                from Registered
                  id = $eventSourceId
                  actor = `${$causedBy.subject}:${$causedBy.name}:${$causedBy.userName}`
        """;

    [Fact]
    public async Task should_project_the_authored_action_identity_without_changing_the_clocked_history_actor()
    {
        var syntax = new ScreenplayCompiler().Parse(Source);
        Assert.True(syntax.Success, string.Join(';', syntax.Diagnostics));
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Registry"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "app.play", Source);
        var bound = new SemanticModelBinder().Bind("Registry", syntax.Value!, SemanticDocumentSet.Create([document], catalog));
        Assert.True(bound.Success, string.Join(';', bound.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(bound.Value!.Model).Plan!;
        var results = (await new SemanticSpecificationExecutor().Run(plan, new([]), new())).Results;
        Assert.Equal(2, results.Count);
        Assert.All(results, result => Assert.True(result.Outcome == SemanticSpecificationOutcome.Passed, string.Join(';', result.Failures)));
    }
}
