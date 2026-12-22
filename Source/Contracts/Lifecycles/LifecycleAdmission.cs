// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Execution;

namespace Cratis.Stage.Contracts.Lifecycles;

/// <summary>
/// Decides which state machines and workflows of a model the Stage runtime drives.
/// </summary>
/// <remarks>
/// Whatever is refused is named with a <c>STAGE-LIFECYCLE-*</c> diagnostic and left out; it is never skipped silently. Its
/// specifications can be verified by the reference evaluator where it covers their behavior.
/// </remarks>
public static class LifecycleAdmission
{
    /// <summary>
    /// Finds what the runtime cannot drive.
    /// </summary>
    /// <param name="plan">The execution plan.</param>
    /// <returns>The refusals, in model order.</returns>
    public static ImmutableArray<LifecycleRefusal> ForRuntime(SemanticExecutionPlan plan) => ForRuntime(plan, null);

    /// <summary>Finds what the runtime cannot drive with the given compiled bodies.</summary>
    /// <param name="plan">The execution plan.</param>
    /// <param name="bodies">The isolated body execution configuration, if available.</param>
    /// <returns>The refusals, in model order.</returns>
    public static ImmutableArray<LifecycleRefusal> ForRuntime(SemanticExecutionPlan plan, SemanticBodyExecution? bodies)
    {
        var refusals = ImmutableArray.CreateBuilder<LifecycleRefusal>();
        refusals.AddRange(StateEntryBodyAdmission.Refusals(plan.Model.Application));
        var refusedWorkflows = new HashSet<string>(StringComparer.Ordinal);
        foreach (var graph in RuntimeGraphs(plan, bodies))
        {
            var found = graph.Refusals.ToList();
            foreach (var trigger in graph.Workflow.Nodes.Where(node => node.Kind == SemanticWorkflowNodeKind.Trigger && node.TriggerKind == SemanticWorkflowTriggerKind.Schedule))
            {
                found.Add(new(LifecycleCodes.ScheduledTrigger, graph.Workflow.Name, $"Trigger '{trigger.Name}' of workflow '{graph.Workflow.Name}' is a schedule; the runtime starts runs from events, states and by hand only.") { Artifact = trigger.Id });
            }

            if (found.Count > 0) refusedWorkflows.Add(graph.Workflow.Name);
            refusals.AddRange(found);
        }

        foreach (var machine in plan.Model.Application.StateMachines)
        {
            foreach (var started in machine.States.SelectMany(state => state.Entering).Where(entry => entry.Kind == SemanticStateEntryKind.StartWorkflow && refusedWorkflows.Contains(entry.Workflow!)))
            {
                refusals.Add(new(LifecycleCodes.SingleTrigger, machine.Name, $"State machine '{machine.Name}' starts workflow '{started.Workflow}', which the runtime does not run; the entering action is left out."));
            }
        }

        return refusals.ToImmutable();
    }

    /// <summary>
    /// Gets the names of the workflows the runtime drives.
    /// </summary>
    /// <param name="plan">The execution plan.</param>
    /// <returns>The executable workflow names.</returns>
    public static IReadOnlySet<string> ExecutableWorkflows(SemanticExecutionPlan plan) => ExecutableWorkflows(plan, null);

    /// <summary>Gets the names of the workflows the runtime drives with the given compiled bodies.</summary>
    /// <param name="plan">The execution plan.</param>
    /// <param name="bodies">The isolated body execution configuration, if available.</param>
    /// <returns>The executable workflow names.</returns>
    public static IReadOnlySet<string> ExecutableWorkflows(SemanticExecutionPlan plan, SemanticBodyExecution? bodies)
    {
        var refused = ForRuntime(plan, bodies).Select(refusal => refusal.Owner).ToHashSet(StringComparer.Ordinal);
        return plan.Model.Application.Workflows.Select(workflow => workflow.Name).Where(name => !refused.Contains(name)).ToHashSet(StringComparer.Ordinal);
    }

    internal static ImmutableArray<WorkflowGraphSpec> RuntimeGraphs(SemanticExecutionPlan plan, SemanticBodyExecution? bodies)
    {
        var starters = plan.Model.Application.StateMachines.SelectMany(machine => machine.States.SelectMany(state => state.Entering)
            .Where(entry => entry.Kind == SemanticStateEntryKind.StartWorkflow && entry.Workflow is not null)
            .Select(entry => (entry.Workflow, Machine: machine.Name)))
            .ToLookup(entry => entry.Workflow, entry => entry.Machine, StringComparer.Ordinal);
        return WorkflowGraphSpecs.ForRuntime(plan, (workflow, node) => ComputeRefusal(plan, workflow, node, starters[workflow.Name], bodies));
    }

    static string? ComputeRefusal(SemanticExecutionPlan plan, SemanticWorkflow workflow, SemanticWorkflowNode node, IEnumerable<string> starters, SemanticBodyExecution? bodies)
    {
        var unit = bodies?.Manifest.Entries.FirstOrDefault(entry => entry.RequirementId == node.RequirementId);
        var unavailable = bodies?.IsAdmitted(node.RequirementId) != true || unit is not { Role: nameof(SemanticImplementationRole.WorkflowCompute), Compute: not null } ||
            !bodies.Bodies.Any(body => body.Requirement.RequirementId == node.RequirementId);
        var refusal = unavailable
            ? $"{WorkflowGraphSpecs.OpaqueCompute(node)} {unit?.DiagnosticMessage ?? BodyDiagnostics.Format(unit?.DiagnosticCode ?? BodyDiagnostics.WorkerFailed, "No admitted workflow compute unit is available.")}"
            : null;
        if (workflow.Nodes.Any(candidate => candidate.Kind == SemanticWorkflowNodeKind.Trigger && candidate.TriggerKind == SemanticWorkflowTriggerKind.Event) &&
            starters.FirstOrDefault() is { } machine)
        {
            var mismatch = $"Workflow '{workflow.Name}' is started by state machine '{machine}', whose state entry supplies no triggering event of the declared type.";
            return refusal is null ? mismatch : $"{mismatch} {refusal}";
        }

        if (refusal is null && UsesProtectedValues(plan, workflow, node))
        {
            return $"Workflow '{workflow.Name}' computes '{node.Name}' from or into personal data or secrets, which compute nodes do not support.";
        }

        return refusal;
    }

    // Compute nodes support neither inputs nor results that carry personal data or secrets.
    static bool UsesProtectedValues(SemanticExecutionPlan plan, SemanticWorkflow workflow, SemanticWorkflowNode node) => ProtectedTypes.Any(
        plan.Model.Application,
        [
            .. plan.ReadModels[workflow.Subject].Properties.Select(property => property.Type),
            .. workflow.Nodes.Where(candidate => candidate.Kind == SemanticWorkflowNodeKind.Trigger && candidate.TriggerKind == SemanticWorkflowTriggerKind.Event)
                .SelectMany(trigger => plan.Events[trigger.Event].Properties).Select(property => property.Type),
            .. workflow.Nodes.Where(candidate => !string.IsNullOrEmpty(candidate.Ability))
                .SelectMany(action => AbilityInputs.Find(plan.Model.Application, action.System, action.Ability)?.Ability.Returns ?? []).Select(field => field.Type),
            .. node.Returns.Select(field => field.Type)
        ]);
}
