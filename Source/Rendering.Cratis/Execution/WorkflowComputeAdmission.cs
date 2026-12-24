// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Execution;

/// <summary>Checks whether the workflow can supply the one typed context expected by a compute unit.</summary>
public static class WorkflowComputeAdmission
{
    /// <summary>Refuses a workflow whose triggering event contract cannot be determined from its definition alone.</summary>
    /// <param name="workflow">The compute node's workflow.</param>
    /// <param name="node">The compute node.</param>
    /// <param name="descriptorCount">The number of context descriptors for the node's requirement.</param>
    /// <returns>A diagnostic naming the affected node, or null when the trigger shape is supported.</returns>
    public static string? TriggerRefusal(SemanticWorkflow workflow, SemanticWorkflowNode node, int descriptorCount)
    {
        var triggers = workflow.Nodes.Where(candidate => candidate.Kind == SemanticWorkflowNodeKind.Trigger).ToArray();
        var events = triggers.Where(trigger => trigger.TriggerKind == SemanticWorkflowTriggerKind.Event)
            .Select(trigger => trigger.Event).Distinct().Count();
        var mixedTriggers = events == 1 && triggers.Any(trigger => trigger.TriggerKind != SemanticWorkflowTriggerKind.Event);
        var reason = (events > 1, mixedTriggers, descriptorCount > 1) switch
        {
            (false, true, _) => "its event trigger is mixed with a non-event trigger",
            (true, _, _) or (_, _, true) => "more than one event context is possible",
            _ => null
        };
        return reason is null ? null : $"Workflow '{workflow.Name}' node '{node.Name}' cannot select a compute context: {reason}.";
    }
}
