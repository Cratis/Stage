// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Host.Lifecycles.given;
using Xunit;

namespace Cratis.Stage.Host.Lifecycles.for_WorkflowComputeSnapshot;

public class when_reading_the_trigger_event
{
    [Theory]
    [InlineData(false, null, false)]
    [InlineData(true, "InvoiceSent", true)]
    [InlineData(true, null, false)]
    public async Task should_identify_the_recorded_event_and_revision(bool payload, string? contract, bool identified)
    {
        var plan = (await a_compute_workflow.Load()).Plan;
        var sent = plan.Events.Values.Single(candidate => candidate.Name == "InvoiceSent");

        var (triggerEvent, revision) = Recorded(payload, contract is null ? null : sent.ContractId.ToString()).ReadTriggerEvent(plan, Workflow(plan));

        Assert.Equal(identified ? sent.Id : null, triggerEvent);
        Assert.Equal(identified ? new EventContractRevision(7) : null, revision);
    }

    [Fact]
    public async Task should_fail_for_an_event_the_workflow_is_not_triggered_by()
    {
        var plan = (await a_compute_workflow.Load()).Plan;
        var other = plan.Events.Values.First(candidate => candidate.Name != "InvoiceSent");

        Assert.Throws<InvalidOperationException>(() => Recorded(true, other.ContractId.ToString()).ReadTriggerEvent(plan, Workflow(plan)));
    }

    static SemanticWorkflow Workflow(Cratis.Screenplay.Semantics.Execution.SemanticExecutionPlan plan) =>
        plan.Model.Application.Workflows.Single(candidate => candidate.Name == a_compute_workflow.Workflow);

    // Read from the recorded JSON format, so runs recorded before the revision was passed on stay readable.
    static WorkflowComputeSnapshot Recorded(bool payload, string? contract)
    {
        var none = SemanticValueWire.Write(SemanticValue.Null);
        var recorded = JsonSerializer.SerializeToElement(new Dictionary<string, object>
        {
            [WorkflowComputeSnapshot.Member] = new
            {
                Subject = none,
                Key = SemanticValueWire.Write(SemanticValue.Text("invoice")),
                Trigger = payload ? SemanticValueWire.Write(SemanticValue.Composite([])) : none,
                Occurred = (DateTimeOffset?)null,
                EventContract = contract,
                EventRevision = contract is null ? (int?)null : 7
            }
        });
        return WorkflowComputeSnapshot.Read(recorded);
    }
}
