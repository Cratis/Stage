// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Realization;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Lifecycles;

internal static class SemanticWorkflowApprovalRenderer
{
    const string Choreography = "global::Cratis.Choreography";

    internal static bool Declares(SemanticApplicationContext context) => Approvals(context).Length > 0;

    internal static RenderedFile? Render(SemanticApplicationContext context)
    {
        var approvals = Approvals(context);
        if (approvals.Length == 0) return null;
        var builder = context.CodeBuilder().Namespace(SemanticLifecycleArtifactRenderer.Namespace(context));
        RenderWaits(builder);
        RenderPersonas(builder, context, approvals);
        foreach (var (workflow, node) in approvals)
        {
            RenderPolicy(builder, context, workflow, node);
            RenderCommand(builder, workflow, node);
        }

        RenderQuery(builder, context, approvals);
        return new(Path.Combine(SemanticLifecycleArtifactRenderer.Folder(context), "WorkflowApprovals.cs"), builder.ToString()) { Sources = [context.Application.Id] };
    }

    static (SemanticWorkflow Workflow, SemanticWorkflowNode Node)[] Approvals(SemanticApplicationContext context) =>
        [.. context.Application.Workflows.SelectMany(workflow => workflow.Nodes.Where(node => node is { Kind: SemanticWorkflowNodeKind.Approval, ApproverKind: SemanticApproverKind.Persona }).Select(node => (workflow, node)))];

    static string Name(SemanticWorkflow workflow, SemanticWorkflowNode node) => $"{Identifiers.ToPascalCase(workflow.Name)}{Identifiers.ToPascalCase(node.Name)}";

    static string PolicyName(SemanticWorkflow workflow, SemanticWorkflowNode node) => $"Workflows.Approve.{workflow.Name}.{node.Name}";

    static void RenderWaits(CSharpCodeBuilder builder) =>
        builder.Summary("Finds the runs of a workflow that wait at an approval, and records the decision on them.")
            .OpenBlock("internal static class WorkflowApprovalWaits")
            .OpenBlock($"internal static async global::System.Threading.Tasks.Task<global::System.Collections.Generic.IReadOnlyList<(string Wait, string Run, string Subject)>> Open(global::Cratis.Chronicle.IEventStore store, string tenant, string workflow, string node)")
            .Line($"var waits = (await store.ReadModels.GetInstances<{Choreography}.Chronicle.Workflows.Listing.OpenWorkflowWait>()).Where(wait => wait.Kind == {Choreography}.Workflows.Waits.WaitKind.Approval && wait.Execution.Node.Value == node).ToList();")
            .Line("if (waits.Count == 0) return [];")
            .Line($"var runs = (await store.ReadModels.GetInstances<{Choreography}.Chronicle.Workflows.Listing.WorkflowRun>()).Where(run => run.Workflow.Value == workflow).ToDictionary(run => run.Id.Value);")
            .Line("return [.. waits.Where(wait => runs.ContainsKey(wait.Run.Value)).Select(wait => (wait.Id.Value, wait.Run.Value, runs[wait.Run.Value].Subject.Id.Value))];")
            .EndBlock().BlankLine()
            .OpenBlock($"internal static async global::System.Threading.Tasks.Task<bool> Resolve({Choreography}.Workflows.IWorkflows workflows, global::Cratis.Chronicle.IEventStore store, string tenant, string workflow, string node, string subject, bool approved, string actor)")
            .Line("var open = (await Open(store, tenant, workflow, node)).Where(wait => wait.Subject == subject).ToList();")
            .Line("if (open.Count == 0) return false;")
            .OpenBlock("foreach (var wait in open)")
            .Line($"await workflows.GetRun(new {Choreography}.Workflows.WorkflowScope(tenant), new {Choreography}.Workflows.WorkflowRunId(wait.Run)).ResolveWait(new {Choreography}.Workflows.Waits.WorkflowWaitId(wait.Wait), approved ? {Choreography}.Workflows.Graphs.WellKnownOutlets.Approved : {Choreography}.Workflows.Graphs.WellKnownOutlets.Rejected, {Choreography}.Workflows.Contracts.WorkflowData.Empty, new {Choreography}.Workflows.WorkflowActor(actor));")
            .EndBlock()
            .Line("return true;")
            .EndBlock()
            .EndBlock().BlankLine();

    static void RenderPersonas(CSharpCodeBuilder builder, SemanticApplicationContext context, (SemanticWorkflow Workflow, SemanticWorkflowNode Node)[] approvals)
    {
        var personas = ApplicationRealizationInput.From(context.Request.Profile)?.Personas ?? [];
        var entries = approvals.Select(approval => approval.Node.Approver!).Distinct(StringComparer.Ordinal)
            .Select(name => personas.First(persona => persona.Mappable && persona.Name == name))
            .Select(persona => $"[{CSharpCodeBuilder.StringLiteral(persona.Name)}] = ([{string.Join(", ", persona.Roles.Select(CSharpCodeBuilder.StringLiteral))}], [{string.Join(", ", persona.Claims.Select(claim => $"({CSharpCodeBuilder.StringLiteral(claim.Type)}, {CSharpCodeBuilder.StringLiteral(claim.Value)})"))}])");
        builder.Summary("Tells whether a caller holds a persona that decides an approval: it holds every role and claim the persona needs.")
            .OpenBlock("internal static class WorkflowApprovalPersonas")
            .Line($"static readonly global::System.Collections.Generic.Dictionary<string, (string[] Roles, (string Type, string Value)[] Claims)> _personas = new() {{ {string.Join(", ", entries)} }};")
            .BlankLine()
            .OpenBlock("internal static bool Holds(global::System.Security.Claims.ClaimsPrincipal principal, string persona)")
            .Line("return principal.Identity?.IsAuthenticated == true && _personas.TryGetValue(persona, out var needs) && needs.Roles.All(principal.IsInRole) && needs.Claims.All(claim => principal.HasClaim(claim.Type, claim.Value));")
            .EndBlock().EndBlock().BlankLine();
    }

    static void RenderPolicy(CSharpCodeBuilder builder, SemanticApplicationContext context, SemanticWorkflow workflow, SemanticWorkflowNode node)
    {
        var name = Name(workflow, node);
        var persona = CSharpCodeBuilder.StringLiteral(node.Approver!);
        builder.Summary($"Allows a caller who is the {node.Approver} persona to decide {node.Name} of the {workflow.Name} workflow.")
            .OpenBlock($"public sealed class {name}ApprovalPolicy : global::Cratis.Arc.Authorization.IAuthorizationPolicy")
            .Line("/// <inheritdoc/>")
            .Line($"public global::System.Threading.Tasks.ValueTask<bool> IsAuthorized(global::Cratis.Arc.Authorization.AuthorizationPolicyContext context, global::System.Threading.CancellationToken cancellationToken) => global::System.Threading.Tasks.ValueTask.FromResult(WorkflowApprovalPersonas.Holds(context.Principal, {persona}));")
            .BlankLine()
            .Line("#pragma warning disable CA2255 // Generated application registration is intentionally initialized at module load.")
            .Line("[global::System.Runtime.CompilerServices.ModuleInitializer]")
            .OpenBlock("internal static void InitializeGeneratedAuthorization()")
            .Line($"global::{context.RootNamespace}.GeneratedPolicies.Registration.Add({CSharpCodeBuilder.StringLiteral(PolicyName(workflow, node))}, services => services.AddArcAuthorizationPolicy<{name}ApprovalPolicy>({CSharpCodeBuilder.StringLiteral(PolicyName(workflow, node))}));")
            .EndBlock()
            .Line("#pragma warning restore CA2255")
            .EndBlock().BlankLine();
    }

    static void RenderCommand(CSharpCodeBuilder builder, SemanticWorkflow workflow, SemanticWorkflowNode node)
    {
        var name = Name(workflow, node);
        var refused = CSharpCodeBuilder.StringLiteral($"Workflow '{workflow.Name}' is not waiting at approval '{node.Name}' for that subject.");
        builder.Summary($"Records the decision on {node.Name} of the {workflow.Name} workflow for one subject.")
            .Attribute("global::Cratis.Arc.Commands.ModelBound.CommandAttribute")
            .Attribute($"global::Cratis.Arc.Authorization.AuthorizeAttribute(Policy = {CSharpCodeBuilder.StringLiteral(PolicyName(workflow, node))})")
            .OpenBlock($"public record Decide{name}Approval(string Subject, bool Approved)")
            .Summary("Resolves the approval the run of the subject is waiting at.")
            .OpenBlock($"public async global::System.Threading.Tasks.Task<global::Cratis.Arc.Validation.ValidationResult?> Handle({Choreography}.Workflows.IWorkflows workflows, global::Cratis.Chronicle.IEventStore store, global::Cratis.Arc.Tenancy.ITenantIdAccessor tenants, global::Cratis.Arc.Authorization.ICurrentPrincipalAccessor principals)")
            .Line("var principal = principals.Current;")
            .Line("var actor = principal?.Identity?.Name ?? principal?.FindFirst(global::System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? \"unknown\";")
            .Line($"var resolved = await WorkflowApprovalWaits.Resolve(workflows, store, tenants.Current.Value, {CSharpCodeBuilder.StringLiteral(workflow.Name)}, {CSharpCodeBuilder.StringLiteral(node.Name)}, Subject, Approved, actor);")
            .Line($"return resolved ? null : global::Cratis.Arc.Validation.ValidationResult.Error({refused}, [\"Subject\"]);")
            .EndBlock().EndBlock().BlankLine();
    }

    static void RenderQuery(CSharpCodeBuilder builder, SemanticApplicationContext context, (SemanticWorkflow Workflow, SemanticWorkflowNode Node)[] approvals)
    {
        var entries = string.Join(", ", approvals.Select(approval => $"({CSharpCodeBuilder.StringLiteral(approval.Workflow.Name)}, {CSharpCodeBuilder.StringLiteral(approval.Node.Name)}, {CSharpCodeBuilder.StringLiteral(approval.Node.Approver!)})"));
        builder.Summary("An approval a run of a workflow is waiting at, which the caller is allowed to decide.")
            .Attribute("global::Cratis.Arc.Queries.ModelBound.ReadModelAttribute")
            .OpenBlock("public record PendingWorkflowApproval(string Workflow, string Node, string Subject)")
            .Line($"static readonly (string Workflow, string Node, string Persona)[] _approvals = [{entries}];")
            .BlankLine()
            .Summary("Gets the approvals waiting for a decision from a persona the caller is.")
            .OpenBlock($"public static async global::System.Threading.Tasks.Task<global::System.Collections.Generic.IEnumerable<PendingWorkflowApproval>> Pending(global::Cratis.Chronicle.IEventStore store, global::Cratis.Arc.Tenancy.ITenantIdAccessor tenants, global::Cratis.Arc.Authorization.ICurrentPrincipalAccessor principals)")
            .Line("var principal = principals.Current;")
            .Line("var pending = new global::System.Collections.Generic.List<PendingWorkflowApproval>();")
            .OpenBlock($"foreach (var approval in _approvals.Where(approval => principal is not null && WorkflowApprovalPersonas.Holds(principal, approval.Persona)))")
            .Line("pending.AddRange((await WorkflowApprovalWaits.Open(store, tenants.Current.Value, approval.Workflow, approval.Node)).Select(wait => new PendingWorkflowApproval(approval.Workflow, approval.Node, wait.Subject)));")
            .EndBlock()
            .Line("return pending;")
            .EndBlock().EndBlock().BlankLine();
    }
}
