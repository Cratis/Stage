// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Execution;

namespace Cratis.Stage.Host.Lifecycles;

/// <summary>The immutable portion of the run's trigger payload consumed only by compute performers.</summary>
/// <param name="Subject">The tagged subject row or portable null.</param>
/// <param name="Key">The tagged key.</param>
/// <param name="Trigger">The tagged event values or portable null.</param>
/// <param name="Occurred">The recorded occurrence, if supplied by the fact.</param>
/// <param name="EventContract">The triggering event contract, if any.</param>
/// <param name="EventRevision">The triggering event contract's revision, if any.</param>
internal sealed record WorkflowComputeSnapshot(
    JsonElement Subject,
    JsonElement Key,
    JsonElement Trigger,
    DateTimeOffset? Occurred,
    string? EventContract,
    int? EventRevision)
{
    // Not a Screenplay property name, so no modeled ForEach items selector can address it.
    internal const string Member = "$stageCompute";
    internal const string StartRefusal = "The workflow compute start does not have the required recorded trigger context.";
    internal const string SizeRefusal = "The trigger data of the workflow compute start exceeds the size a run can record.";

    internal static WorkflowComputeSnapshot Record(
        SemanticExecutionPlan plan,
        SemanticWorkflow workflow,
        SemanticValue key,
        ImmutableArray<SemanticPropertyValue> subject,
        SemanticFact? fact)
    {
        var trigger = workflow.Nodes.FirstOrDefault(node => node.Kind == SemanticWorkflowNodeKind.Trigger);
        if (trigger is null || trigger.TriggerKind is not (SemanticWorkflowTriggerKind.Event or SemanticWorkflowTriggerKind.StateEntered or SemanticWorkflowTriggerKind.Manual) ||
            (trigger.TriggerKind == SemanticWorkflowTriggerKind.Event && (fact is null || fact.EventContract != trigger.Event || !Equals(fact.Destination, key))))
        {
            throw new InvalidOperationException(StartRefusal);
        }

        var contract = trigger.TriggerKind == SemanticWorkflowTriggerKind.Event ? plan.Events[trigger.Event] : null;
        if (contract?.Revision.Value > int.MaxValue) throw new InvalidOperationException(StartRefusal);

        return new(
            SemanticValueWire.Write(subject.IsDefault ? SemanticValue.Null : SemanticValue.Composite(subject)),
            SemanticValueWire.Write(key),
            SemanticValueWire.Write(contract is null ? SemanticValue.Null : SemanticValue.Composite(fact!.Values)),
            fact?.Occurred,
            contract?.ContractId.ToString(),
            contract is null ? null : checked((int)contract.Revision.Value));
    }

    internal static WorkflowComputeSnapshot Read(JsonElement payload) =>
        payload.GetProperty(Member).Deserialize<WorkflowComputeSnapshot>() ?? throw new JsonException();

    // The run records the contract id, so the event is resolved against the workflow's current event triggers; the revision is the recorded one.
    internal (SemanticId? Event, EventContractRevision? Revision) ReadTriggerEvent(SemanticExecutionPlan plan, SemanticWorkflow workflow)
    {
        if (EventContract is null) return (null, null);

        var trigger = workflow.Nodes.First(node =>
            node.Kind == SemanticWorkflowNodeKind.Trigger &&
            node.TriggerKind == SemanticWorkflowTriggerKind.Event &&
            plan.Events[node.Event].ContractId.ToString() == EventContract);
        return (trigger.Event, new(checked((uint)EventRevision!.Value)));
    }

    internal SemanticCompositeValue? ReadSubject() => ReadRow(Subject);

    internal SemanticCompositeValue? ReadTrigger() => ReadRow(Trigger);

    static SemanticCompositeValue? ReadRow(JsonElement value) => SemanticValueWire.Read(value) switch
    {
        SemanticCompositeValue row => row,
        SemanticNullValue => null,
        _ => throw new JsonException()
    };
}
