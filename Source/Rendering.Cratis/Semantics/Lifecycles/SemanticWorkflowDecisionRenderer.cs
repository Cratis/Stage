// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Lifecycles;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Lifecycles;

internal static class SemanticWorkflowDecisionRenderer
{
    const string Workflows = "global::Cratis.Choreography.Workflows";

    internal static RenderedFile? Render(SemanticApplicationContext context)
    {
        var decisions = context.Application.Workflows
            .SelectMany(workflow => workflow.Nodes.Where(node => node.Kind == SemanticWorkflowNodeKind.Decision).Select(node => (workflow, node)))
            .ToArray();
        if (decisions.Length == 0) return null;
        var types = new SemanticTypeSystem(context);
        var builder = context.CodeBuilder().Namespace(SemanticLifecycleArtifactRenderer.Namespace(context));
        foreach (var (workflow, node) in decisions)
        {
            var model = context.ReadModels[workflow.Subject];
            var modelType = types.SliceType(model.Id, model.Name);
            var cls = $"Decide{Identifiers.ToPascalCase(workflow.Name)}{Identifiers.ToPascalCase(node.Name)}";
            var missing = CSharpCodeBuilder.StringLiteral($"The subject of {workflow.Name} is not in the read model {model.Name}.");
            var applicationStore = CSharpCodeBuilder.StringLiteral(context.Application.Name);
            builder.Summary($"Decides {node.Name} of the {workflow.Name} workflow from the {model.Name} of its subject.")
                .OpenBlock($"public sealed class {cls}(global::Cratis.Choreography.Chronicle.StateMachines.IStateMachineEventStores stores, global::Microsoft.Extensions.Options.IOptions<global::Cratis.Choreography.Chronicle.Workflows.EventSourcedWorkflowsOptions> workflowOptions, global::Microsoft.Extensions.Configuration.IConfiguration configuration) : {Workflows}.Adapters.IWorkflowNodePerformer")
                .Line("/// <inheritdoc/>")
                .Line($"public {Workflows}.Graphs.CapabilityReference Capability => new({CSharpCodeBuilder.StringLiteral(WorkflowGraphSpecs.DecideCapability(workflow.Name, node.Name))}, 1);")
                .BlankLine()
                .Line("/// <inheritdoc/>")
                .OpenBlock($"public async global::System.Threading.Tasks.Task<{Workflows}.Adapters.WorkflowNodeOutcome> Perform({Workflows}.Adapters.WorkflowNodeInvocation invocation, global::System.Threading.CancellationToken cancellationToken)")
                .Line("var key = global::System.Text.Json.Nodes.JsonNode.Parse(invocation.Input.Value)?[\"trigger\"]?[\"subject\"]?[\"id\"]?.GetValue<string>() ?? string.Empty;")
                .Line($"{modelType} model = null!;")
                .OpenBlock("try")
                .Line("var options = workflowOptions.Value;")
                .Line("var tenant = options.NamespaceFor(invocation.Run.Scope);")
                .Line($"if (tenant is null || string.IsNullOrWhiteSpace(tenant.Value) || tenant == global::Cratis.Chronicle.EventStoreNamespaceName.NotSet || options.ScopeFor(tenant) != invocation.Run.Scope) return {Workflows}.Adapters.WorkflowNodeOutcome.Failed({missing});")
                .Line($"var store = await stores.Get(configuration[\"Cratis:Chronicle:EventStore\"] is {{ Length: > 0 }} name ? name : {applicationStore}, tenant);")
                .Line($"model = await store.ReadModels.GetInstanceById<{modelType}>(key);")
                .EndBlock()
                .Line("#pragma warning disable CA1031 // A missing or unreadable subject fails the node.")
                .OpenBlock("catch (global::System.Exception exception) when (!(exception is global::System.OperationCanceledException && cancellationToken.IsCancellationRequested))")
                .Line("model = null!;")
                .EndBlock()
                .Line("#pragma warning restore CA1031")
                .Line($"if (global::System.Object.ReferenceEquals(model, null)) return {Workflows}.Adapters.WorkflowNodeOutcome.Failed({missing});")
                .Line($"return {Workflows}.Adapters.WorkflowNodeOutcome.Succeeded({SemanticLifecycleExpressions.Guard(node.Condition!, model, types)} ? {CSharpCodeBuilder.StringLiteral(node.WhenTrue!)} : {CSharpCodeBuilder.StringLiteral(node.WhenFalse!)});")
                .EndBlock().EndBlock().BlankLine();
        }

        return new(Path.Combine(SemanticLifecycleArtifactRenderer.Folder(context), "WorkflowDecisions.cs"), builder.ToString()) { Sources = [context.Application.Id] };
    }
}
