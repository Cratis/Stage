// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Naming.Imports;
using Cratis.Stage.Rendering.Cratis.Realization;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Lifecycles;

internal static class SemanticWorkflowApprovalRenderer
{
    const string Choreography = "global::Cratis.Choreography";
    const string WorkflowOptions = $"global::Microsoft.Extensions.Options.IOptions<{Choreography}.Chronicle.Workflows.EventSourcedWorkflowsOptions>";
    const string EventStores = $"{Choreography}.Chronicle.StateMachines.IStateMachineEventStores";
    const string TenantAccessor = "global::Cratis.Arc.Tenancy.ITenantIdAccessor";
    const string PrincipalAccessor = "global::Cratis.Arc.Authorization.ICurrentPrincipalAccessor";

    internal static bool Declares(SemanticApplicationContext context) => Approvals(context).Length > 0;

    internal static RenderedFile? Render(SemanticApplicationContext context)
    {
        var approvals = Approvals(context);
        if (approvals.Length == 0) return null;
        if (ApplicationRealizationInput.From(context.Request.Profile)?.Onboarding is null)
        {
            throw UnsupportedSemanticRendering.For("workflow approval", "persona grants require onboarding");
        }

        if (approvals.Any(approval => approval.Node.ExpiresAfter is not null))
        {
            throw UnsupportedSemanticRendering.For("workflow approval", "timed approvals require atomic deadline enforcement by Choreography");
        }

        // Onboarding emits this template outside the semantic type inventory.
        var memberPersonaClaims = new GeneratedTypeName(OnboardingNamespace(context), "MemberPersonaClaims");
        var builder = new CSharpCodeBuilder(GeneratedProjects.Application, [.. context.GeneratedTypes, memberPersonaClaims], context.Request.Scope.Kind == ArtifactRenderScopeKind.Application)
            .Namespace(SemanticLifecycleArtifactRenderer.Namespace(context));
        RenderWaits(builder);
        foreach (var (workflow, node) in approvals)
        {
            RenderPolicy(builder, context, workflow, node);
            RenderCommand(builder, context, workflow, node);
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
            .OpenBlock($"internal static {Choreography}.Workflows.WorkflowScope? ScopeFor(string tenant, {Choreography}.Chronicle.Workflows.EventSourcedWorkflowsOptions options)")
            .Line("if (string.IsNullOrWhiteSpace(tenant) || tenant == global::Cratis.Chronicle.EventStoreNamespaceName.NotSet.Value) return null;")
            .Line("var scope = options.ScopeFor(new global::Cratis.Chronicle.EventStoreNamespaceName(tenant));")
            .Line("return scope is not null && !string.IsNullOrWhiteSpace(scope.Value) && options.NamespaceFor(scope)?.Value == tenant ? scope : null;")
            .EndBlock().BlankLine()
            .OpenBlock($"internal static async global::System.Threading.Tasks.Task<global::System.Collections.Generic.IReadOnlyList<{Choreography}.Chronicle.Workflows.Listing.OpenWorkflowWait>> Open(global::Cratis.Chronicle.IEventStore store, string node)")
            .Line($"return [.. (await store.ReadModels.GetInstances<{Choreography}.Chronicle.Workflows.Listing.OpenWorkflowWait>()).Where(wait => wait.Kind == {Choreography}.Workflows.Waits.WaitKind.Approval && wait.Execution.Node.Value == node)];")
            .EndBlock().BlankLine()
            .OpenBlock($"internal static async global::System.Threading.Tasks.Task<global::System.Collections.Generic.IReadOnlyList<({Choreography}.Chronicle.Workflows.Listing.OpenWorkflowWait Wait, string Subject)>> Pending(global::Cratis.Chronicle.IEventStore store, string workflow, string node)")
            .Line("var waits = await Open(store, node);")
            .Line("if (waits.Count == 0) return [];")
            .Line($"var runs = (await store.ReadModels.GetInstances<{Choreography}.Chronicle.Workflows.Listing.WorkflowRun>()).Where(run => run.Workflow.Value == workflow).ToDictionary(run => run.Id.Value);")
            .Line("return [.. waits.Where(wait => runs.ContainsKey(wait.Run.Value)).Select(wait => (wait, runs[wait.Run.Value].Subject.Id.Value))];")
            .EndBlock().BlankLine()
            .OpenBlock($"internal static async global::System.Threading.Tasks.Task<{Choreography}.Workflows.Runs.DecisionReceipt?> Resolve({Choreography}.Workflows.IWorkflows workflows, {Choreography}.Workflows.WorkflowScope scope, {Choreography}.Chronicle.Workflows.Listing.OpenWorkflowWait wait, bool approved, string actor)")
            .Line($"if (wait.Deadline != {Choreography}.Workflows.Waits.WaitDeadline.None) return null;")
            .Line("var run = workflows.GetRun(scope, wait.Run);")
            .Line($"var receipts = run as {Choreography}.Workflows.Runs.IWorkflowRunReceipts ?? run.AsReference<{Choreography}.Workflows.Runs.IWorkflowRunReceipts>();")
            .Line($"return await receipts.ResolveWait(wait.Id, approved ? {Choreography}.Workflows.Graphs.WellKnownOutlets.Approved : {Choreography}.Workflows.Graphs.WellKnownOutlets.Rejected, {Choreography}.Workflows.Contracts.WorkflowData.Empty, new {Choreography}.Workflows.WorkflowActor(actor), {Choreography}.Workflows.Runs.DecisionRequestId.None);")
            .EndBlock().EndBlock().BlankLine();

    static string OnboardingNamespace(SemanticApplicationContext context) => $"{context.RootNamespace}.{RealizationArtifacts.OnboardingFolder}";

    static string Holds(SemanticApplicationContext context, string principal, string tenant, string persona) =>
        $"global::{OnboardingNamespace(context)}.MemberPersonaClaims.Holds({principal}, {tenant}, {persona})";

    static void RenderPolicy(CSharpCodeBuilder builder, SemanticApplicationContext context, SemanticWorkflow workflow, SemanticWorkflowNode node)
    {
        var name = Name(workflow, node);
        var persona = CSharpCodeBuilder.StringLiteral(node.Approver!);
        builder.Summary($"Allows a caller who is the {node.Approver} persona to decide {node.Name} of the {workflow.Name} workflow.")
            .OpenBlock($"public sealed class {name}ApprovalPolicy({TenantAccessor} tenants) : global::Cratis.Arc.Authorization.IAuthorizationPolicy")
            .Line("/// <inheritdoc/>")
            .Line($"public global::System.Threading.Tasks.ValueTask<bool> IsAuthorized(global::Cratis.Arc.Authorization.AuthorizationPolicyContext context, global::System.Threading.CancellationToken cancellationToken) => global::System.Threading.Tasks.ValueTask.FromResult({Holds(context, "context.Principal", "tenants.Current.Value", persona)});")
            .BlankLine()
            .Line("#pragma warning disable CA2255 // Generated application registration is intentionally initialized at module load.")
            .Line("[global::System.Runtime.CompilerServices.ModuleInitializer]")
            .OpenBlock("internal static void InitializeGeneratedAuthorization()")
            .Line($"global::{context.RootNamespace}.GeneratedPolicies.Registration.Add({CSharpCodeBuilder.StringLiteral(PolicyName(workflow, node))}, services => services.AddArcAuthorizationPolicy<{name}ApprovalPolicy>({CSharpCodeBuilder.StringLiteral(PolicyName(workflow, node))}));")
            .EndBlock()
            .Line("#pragma warning restore CA2255")
            .EndBlock().BlankLine();
    }

    static void RenderCommand(CSharpCodeBuilder builder, SemanticApplicationContext context, SemanticWorkflow workflow, SemanticWorkflowNode node)
    {
        var name = Name(workflow, node);
        var refused = CSharpCodeBuilder.StringLiteral($"Workflow '{workflow.Name}' is not waiting at approval '{node.Name}' for that subject.");
        var ambiguous = CSharpCodeBuilder.StringLiteral($"Several runs of workflow '{workflow.Name}' wait at approval '{node.Name}' for that subject; choose one by its wait.");
        var persona = CSharpCodeBuilder.StringLiteral(node.Approver!);
        builder.Summary($"Records the decision on {node.Name} of the {workflow.Name} workflow for one run of the subject.")
            .Attribute("global::Cratis.Arc.Commands.ModelBound.CommandAttribute")
            .Attribute($"global::Cratis.Arc.Authorization.AuthorizeAttribute(Policy = {CSharpCodeBuilder.StringLiteral(PolicyName(workflow, node))})")
            .OpenBlock($"public record Decide{name}Approval(string Subject, bool Approved, string? Wait = null)")
            .Summary("Resolves the approval one run of the subject is waiting at; <c>Wait</c> selects the run when the subject has several.")
            .OpenBlock($"public async global::System.Threading.Tasks.Task<global::Cratis.Arc.Validation.ValidationResult?> Handle({Choreography}.Workflows.IWorkflows workflows, {EventStores} stores, {WorkflowOptions} workflowOptions, {TenantAccessor} tenants, {PrincipalAccessor} principals)")
            .Line("var principal = principals.Current;")
            .Line("var tenant = tenants.Current.Value;")
            .Line($"if (principal is null || !{Holds(context, "principal", "tenant", persona)}) return global::Cratis.Arc.Validation.ValidationResult.Error({refused}, [\"Subject\"]);")
            .Line("var options = workflowOptions.Value;")
            .Line("var scope = WorkflowApprovalWaits.ScopeFor(tenant, options);")
            .Line($"if (scope is null) return global::Cratis.Arc.Validation.ValidationResult.Error({refused}, [\"Subject\"]);")
            .Line("var store = await stores.Get(options.EventStore, new global::Cratis.Chronicle.EventStoreNamespaceName(tenant));")
            .Line($"var waits = (await WorkflowApprovalWaits.Pending(store, {CSharpCodeBuilder.StringLiteral(workflow.Name)}, {CSharpCodeBuilder.StringLiteral(node.Name)})).Where(wait => wait.Subject == Subject && (string.IsNullOrWhiteSpace(Wait) || wait.Wait.Id.Value == Wait)).ToList();")
            .Line($"if (waits.Count == 0) return global::Cratis.Arc.Validation.ValidationResult.Error({refused}, [\"Subject\"]);")
            .Line($"if (waits.Count > 1) return global::Cratis.Arc.Validation.ValidationResult.Error({ambiguous}, [\"Wait\"], reasonDetail: \"WorkflowApprovalAmbiguous\");")
            .Line("var actor = principal.Identity?.Name ?? principal.FindFirst(global::System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? \"unknown\";")
            .Line("var (wait, _) = waits[0];")
            .Line("var receipt = await WorkflowApprovalWaits.Resolve(workflows, scope, wait, Approved, actor);")
            .Line($"if (receipt is null || receipt.Winner?.Outlet == {Choreography}.Workflows.Graphs.WellKnownOutlets.Expired) return global::Cratis.Arc.Validation.ValidationResult.Error(\"The workflow approval has a deadline or has expired.\", [\"Subject\"], reasonDetail: \"WorkflowApprovalExpired\");")
            .Line($"if (receipt.Outcome == {Choreography}.Workflows.Runs.DecisionReceiptOutcome.Conflict) return global::Cratis.Arc.Validation.ValidationResult.Error(\"A conflicting workflow approval decision was already recorded.\", [\"Subject\"], reasonDetail: \"WorkflowApprovalConflict\");")
            .Line($"if (receipt.Outcome is not ({Choreography}.Workflows.Runs.DecisionReceiptOutcome.Accepted or {Choreography}.Workflows.Runs.DecisionReceiptOutcome.AlreadyDecided)) return global::Cratis.Arc.Validation.ValidationResult.Error({refused}, [\"Subject\"]);")
            .Line("return null;")
            .EndBlock().EndBlock().BlankLine();
    }

    static void RenderQuery(CSharpCodeBuilder builder, SemanticApplicationContext context, (SemanticWorkflow Workflow, SemanticWorkflowNode Node)[] approvals)
    {
        var entries = string.Join(", ", approvals.Select(approval => $"({CSharpCodeBuilder.StringLiteral(approval.Workflow.Name)}, {CSharpCodeBuilder.StringLiteral(approval.Node.Name)}, {CSharpCodeBuilder.StringLiteral(approval.Node.Approver!)})"));
        builder.Summary("An approval a run of a workflow is waiting at, which the caller is allowed to decide.")
            .Attribute("global::Cratis.Arc.Queries.ModelBound.ReadModelAttribute")
            .OpenBlock("public record PendingWorkflowApproval(string Workflow, string Node, string Subject, string Run, string Wait)")
            .Line($"static readonly (string Workflow, string Node, string Persona)[] _approvals = [{entries}];")
            .BlankLine()
            .Summary("Gets the approvals waiting for a decision from a persona the caller is.")
            .OpenBlock($"public static async global::System.Threading.Tasks.Task<global::System.Collections.Generic.IEnumerable<PendingWorkflowApproval>> Pending({EventStores} stores, {WorkflowOptions} workflowOptions, {TenantAccessor} tenants, {PrincipalAccessor} principals)")
            .Line("var principal = principals.Current;")
            .Line("if (principal is null) return [];")
            .Line("var tenant = tenants.Current.Value;")
            .Line($"var approvals = _approvals.Where(approval => {Holds(context, "principal", "tenant", "approval.Persona")}).ToList();")
            .Line("if (approvals.Count == 0) return [];")
            .Line("var options = workflowOptions.Value;")
            .Line("if (WorkflowApprovalWaits.ScopeFor(tenant, options) is null) return [];")
            .Line("var store = await stores.Get(options.EventStore, new global::Cratis.Chronicle.EventStoreNamespaceName(tenant));")
            .Line("var pending = new global::System.Collections.Generic.List<PendingWorkflowApproval>();")
            .OpenBlock("foreach (var approval in approvals)")
            .Line($"pending.AddRange((await WorkflowApprovalWaits.Pending(store, approval.Workflow, approval.Node)).Where(wait => wait.Wait.Deadline == {Choreography}.Workflows.Waits.WaitDeadline.None).Select(wait => new PendingWorkflowApproval(approval.Workflow, approval.Node, wait.Subject, wait.Wait.Run.Value, wait.Wait.Id.Value)));")
            .EndBlock()
            .Line("return pending;")
            .EndBlock().EndBlock().BlankLine();
    }
}
