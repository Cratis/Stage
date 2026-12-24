// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;
using Cratis.Choreography.Workflows.Adapters;
using Cratis.Choreography.Workflows.Contracts;
using Cratis.Choreography.Workflows.Graphs;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Lifecycles;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Host.Lifecycles;

internal sealed partial class StageWorkflowPerformers
{
    /// <summary>Runs one compiled compute body from the recorded trigger and earlier node outputs.</summary>
    /// <param name="plan">The execution plan.</param>
    /// <param name="workflow">The workflow owning the compute.</param>
    /// <param name="node">The compute node translated for the engine.</param>
    /// <param name="bodies">The admitted body execution configuration.</param>
    sealed class ComputePerformer(SemanticExecutionPlan plan, SemanticWorkflow workflow, WorkflowGraphNodeSpec node, SemanticBodyExecution bodies) : IWorkflowNodePerformer
    {
        /// <inheritdoc/>
        public CapabilityReference Capability { get; } = new(node.Capability, 1);

        /// <inheritdoc/>
        public async Task<WorkflowNodeOutcome> Perform(WorkflowNodeInvocation invocation, CancellationToken cancellationToken)
        {
            try
            {
                using var input = JsonDocument.Parse(invocation.Input.Value);
                var snapshot = WorkflowComputeSnapshot.Read(input.RootElement.GetProperty("trigger").GetProperty("payload"));
                var earlier = Earlier(input.RootElement.GetProperty("nodes"));
                var (triggerEvent, triggerEventRevision) = snapshot.ReadTriggerEvent(plan, workflow);
                var context = new SemanticComputeContext(
                    workflow.Name,
                    node.Source.Name,
                    snapshot.ReadSubject(),
                    SemanticValueWire.Read(snapshot.Key),
                    snapshot.ReadTrigger(),
                    earlier,
                    null,
                    snapshot.Occurred)
                {
                    TriggerEvent = triggerEvent,
                    TriggerEventRevision = triggerEventRevision
                };
                var body = bodies.Bodies.Single(candidate => candidate.Requirement.RequirementId == node.Source.RequirementId);
                await using var provider = await bodies.CreateAsync(plan.Model.Application, ImmutableDictionary<string, SemanticImplementationBody>.Empty, cancellationToken);
                return Outcome(await provider.ComputeAsync(body, context, cancellationToken));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // Neither recorded values nor worker/serializer exception text belongs in the run history.
                return Failed(null);
            }
        }

        static WorkflowNodeOutcome Failed(string? diagnostic) => diagnostic switch
        {
            not null when diagnostic.StartsWith(BodyDiagnostics.ExceededTime + ":", StringComparison.Ordinal) =>
                WorkflowNodeOutcome.Failed(BodyDiagnostics.Format(BodyDiagnostics.ExceededTime, "Workflow compute exceeded its time limit.")),
            not null when diagnostic.StartsWith(BodyDiagnostics.ExceededMemory + ":", StringComparison.Ordinal) =>
                WorkflowNodeOutcome.Failed(BodyDiagnostics.Format(BodyDiagnostics.ExceededMemory, "Workflow compute exceeded its memory limit.")),
            _ => WorkflowNodeOutcome.Failed(BodyDiagnostics.Format(BodyDiagnostics.WorkerFailed, "Workflow compute did not produce a valid result."))
        };

        ImmutableDictionary<string, ImmutableArray<SemanticAbilityFieldValue>> Earlier(JsonElement outputs)
        {
            var earlier = ImmutableDictionary.CreateBuilder<string, ImmutableArray<SemanticAbilityFieldValue>>(StringComparer.Ordinal);
            foreach (var previous in workflow.Nodes.Where(candidate => candidate.Name != node.Source.Name))
            {
                if (!outputs.TryGetProperty(previous.Name, out var record)) continue;
                var returns = previous.Kind == SemanticWorkflowNodeKind.Action && AbilityInputs.Find(plan.Model.Application, previous.System, previous.Ability) is { } ability
                    ? ability.Ability.Returns
                    : previous.Returns;
                if (returns.IsDefaultOrEmpty) continue;

                var comparer = previous.Kind == SemanticWorkflowNodeKind.Compute ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
                var fields = record.EnumerateObject().ToDictionary(field => field.Name, field => field.Value, comparer);
                earlier.Add(previous.Name, [.. returns.Where(field => fields.ContainsKey(field.Name)).Select(field =>
                    new SemanticAbilityFieldValue(field.Name, SemanticJsonValues.Bind(fields[field.Name], field.Type, plan.Model)))]);
            }

            return earlier.ToImmutable();
        }

        WorkflowNodeOutcome Outcome(SemanticComputeBodyResult result)
        {
            if (result.Diagnostic is not null) return Failed(result.Diagnostic);

            var outlet = result.Outlet ?? (node.Outlets is ["next"] ? "next" : null);
            if (outlet is null || !node.Outlets.Contains(outlet, StringComparer.Ordinal)) return Failed(null);

            return Output(result.Returned) is { } output
                ? WorkflowNodeOutcome.Succeeded(new OutletName(outlet), output)
                : Failed(null);
        }

        WorkflowData? Output(ImmutableArray<SemanticAbilityFieldValue> returned)
        {
            if (returned.IsDefault || returned.Length != node.Source.Returns.Length) return null;

            // The provider has already validated names and types recursively against the compiled shape.
            var values = returned.ToDictionary(field => field.Name, field => field.Value, StringComparer.Ordinal);
            var output = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var field in node.Source.Returns)
            {
                if (!values.TryGetValue(field.Name, out var value)) return null;
                output.Add(field.Name, SemanticJsonValues.ToObject(value, field.Type, plan.Model.Application));
            }

            return new WorkflowData(JsonSerializer.Serialize(output));
        }
    }
}
