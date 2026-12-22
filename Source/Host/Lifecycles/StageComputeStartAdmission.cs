// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Choreography.Workflows;
using Cratis.Choreography.Workflows.Definitions;
using Cratis.Choreography.Workflows.Triggers;
using Cratis.DependencyInjection;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Lifecycles;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Host.Lifecycles;

/// <summary>Refuses starts that bypass Stage's fact driver and lack the recorded compute context.</summary>
/// <param name="plan">The Stage model, if loaded.</param>
[IgnoreConvention]
internal sealed class StageComputeStartAdmission(SemanticExecutionPlan? plan = null) : IWorkflowAdmissionPolicy
{
    /// <inheritdoc/>
    public Task<IEnumerable<WorkflowAdmissionRejection>> Check(WorkflowKey workflow, WorkflowDefinitionSnapshot definition, WorkflowTrigger trigger)
    {
        var model = definition.Area.Value == StageWorkflowDefinitions.Area
            ? plan?.Model.Application.Workflows.FirstOrDefault(candidate => candidate.Name == workflow.Workflow.Value)
            : null;
        return Task.FromResult<IEnumerable<WorkflowAdmissionRejection>>(
            model is not null && model.Nodes.Any(node => node.Kind == SemanticWorkflowNodeKind.Compute) && !Matches(model, trigger)
                ? [new(WorkflowComputeSnapshot.StartRefusal)]
                : []);
    }

    bool Matches(SemanticWorkflow workflow, WorkflowTrigger trigger)
    {
        if (trigger.Source.Value != "stage" || trigger.Kind is not (WorkflowTriggerKind.Signal or WorkflowTriggerKind.StageHook)) return false;

        try
        {
            using var document = JsonDocument.Parse(trigger.Payload.Value);
            var snapshot = WorkflowComputeSnapshot.Read(document.RootElement);
            var key = SemanticValueWire.Read(snapshot.Key);
            if (LifecycleSubjects.KeyText(key) != trigger.Subject.Id.Value) return false;

            _ = snapshot.ReadSubject();

            var declared = workflow.Nodes.SingleOrDefault(node => node.Kind == SemanticWorkflowNodeKind.Trigger);
            if (declared?.TriggerKind == SemanticWorkflowTriggerKind.Event && plan is not null && plan.Events.TryGetValue(declared.Event, out var contract))
            {
                return trigger.Kind == WorkflowTriggerKind.Signal && snapshot.EventContract == contract.ContractId.ToString() &&
                    snapshot.EventRevision == contract.Revision.Value && trigger.Contract.Id.Value == snapshot.EventContract &&
                    trigger.Contract.Version.Value == snapshot.EventRevision && snapshot.ReadTrigger() is not null;
            }

            return (declared?.TriggerKind is SemanticWorkflowTriggerKind.StateEntered or SemanticWorkflowTriggerKind.Manual) &&
                trigger.Kind == WorkflowTriggerKind.StageHook && snapshot.EventContract is null && snapshot.EventRevision is null && snapshot.ReadTrigger() is null;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or UnsupportedSemanticValue or FormatException)
        {
            return false;
        }
    }
}
