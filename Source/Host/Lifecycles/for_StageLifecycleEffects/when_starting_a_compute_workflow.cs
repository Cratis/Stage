// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows;
using Cratis.Choreography.Workflows.Runs;
using Cratis.Choreography.Workflows.Triggers;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.Lifecycles.given;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.Lifecycles.for_StageLifecycleEffects;

public class when_starting_a_compute_workflow
{
    [Theory]
    [InlineData(10, true)]
    [InlineData(40_000, false)]
    public async Task should_only_start_a_run_that_fits_the_record_limit(int length, bool starts)
    {
        var plan = (await a_compute_workflow.Load()).Plan;
        var workflow = plan.Model.Application.Workflows.Single(candidate => candidate.Name == a_compute_workflow.Workflow);
        var key = SemanticValue.Text("invoice");
        var status = plan.ReadModels[workflow.Subject].Properties.Single(property => property.Name == "status");
        var fact = new SemanticFact(plan.Events.Values.Single(contract => contract.Name == "InvoiceSent").Id, key, []) { Occurred = DateTimeOffset.UnixEpoch };
        var workflows = Substitute.For<IWorkflows>();
        workflows.Start(Arg.Any<WorkflowScope>(), Arg.Any<WorkflowId>(), Arg.Any<WorkflowTrigger>()).Returns(WorkflowAdmission.To(new("run")));
        var effects = new StageLifecycleEffects(plan, Substitute.For<ISemanticRuntime>(), workflows, new(plan, () => null), Substitute.For<IGrainFactory>());

        var failure = await Record.ExceptionAsync(() => effects.Start(workflow, key, "1", [new(status.Id, SemanticValue.Text(new string('x', length)))], fact));

        failure?.Message.ShouldEqual(WorkflowComputeSnapshot.SizeRefusal);
        (failure is null).ShouldEqual(starts);
        await workflows.Received(starts ? 1 : 0).Start(Arg.Any<WorkflowScope>(), new(a_compute_workflow.Workflow), Arg.Any<WorkflowTrigger>());
    }
}
