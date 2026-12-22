// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Lifecycles.for_LifecycleAdmission.given;
using Xunit;

namespace Cratis.Stage.Contracts.Lifecycles.for_WorkflowGraphSpecs;

public class when_a_workflow_contains_compute : Specification
{
    WorkflowGraphSpec _graph = null!;

    void Because()
    {
        const string ComputeWorkflow = """
            workflow ScoreInvoice
              for Invoice
              trigger Sent on InvoiceSent
                -> Score
              compute Score
                returns
                  points Int
                ```csharp
                return new { points = 10 };
                ```
                next -> Tag
              action Tag invokes TagInvoice
            """;
        var plan = a_lifecycle_source.Plan(a_lifecycle_source.Source + "\n\n" + ComputeWorkflow);
        _graph = WorkflowGraphSpecs.For(plan).Single(graph => graph.Workflow.Name == "ScoreInvoice");
    }

    [Fact] void should_not_be_executable() => _graph.IsExecutable.ShouldBeFalse();

    [Fact]
    void should_report_compute_as_unsupported() =>
        Assert.Contains(_graph.Refusals, refusal => refusal.Code == "STAGE-LIFECYCLE-013" && refusal.Artifact == _graph.Workflow.Nodes.Single(node => node.Name == "Score").Id);
}
