// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticRunAdmission;

public class when_admitting_possible_events : Specification
{
    const string Source = """
        module Orders
          feature Ordering
            slice StateChange Place
              command PlaceOrder
                orderId Uuid identifier
                handler
                  may produce
                    OrderPlaced
                  ```csharp
                  result.Add(new OrderPlaced());
                  ```
              event OrderPlaced
        """;

    SemanticRuntimeAdmission _admission = null!;
    SemanticAdmissionEntry _command = null!;

    void Because()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("PossibleEventsAdmission"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("orders"), "orders", "Orders.play", Source);
        var compilation = new SemanticModelCompiler().Compile("PossibleEventsAdmission", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model).Plan;
        _admission = new(plan);
        _command = _admission.Entries.Single(entry => entry.Artifact == plan.Commands.Values.Single().Id.ToString());
    }

    [Fact] void should_not_block_the_application() => _admission.Blocking.ShouldBeEmpty();
    [Fact] void should_refuse_the_handler_per_command() => _command.Status.ShouldEqual("unsupported");
    [Fact] void should_report_the_unexecuted_v2_contract() => Assert.Contains("Result contract v2 (may produce) is not executed at runtime yet.", _command.Details, StringComparison.Ordinal);
    [Fact] void should_keep_the_implementation_body_refusal() => Assert.StartsWith("STAGE-IMPL-002:", _command.Details, StringComparison.Ordinal);
}
#endif
