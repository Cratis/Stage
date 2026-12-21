// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text;
using Cratis.Arc.Authorization;
using Cratis.Arc.Tenancy;
using Cratis.Arc.Validation;
using Cratis.Choreography.Chronicle.StateMachines;
using Cratis.Choreography.Chronicle.Workflows;
using Cratis.Choreography.Chronicle.Workflows.Listing;
using Cratis.Choreography.Workflows;
using Cratis.Choreography.Workflows.Adapters;
using Cratis.Choreography.Workflows.Contracts;
using Cratis.Choreography.Workflows.Graphs;
using Cratis.Choreography.Workflows.Runs;
using Cratis.Choreography.Workflows.Waits;
using Cratis.Chronicle;
using Cratis.Chronicle.ReadModels;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Lifecycles.for_LifecycleAdmission.given;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Lifecycles.for_SemanticLifecycleArtifactRenderer;

public class when_rendering_a_decision_and_a_persona_approval
{
    const string Tenant = "tenant-a";
    const string OtherTenant = "tenant-b";
    const string WorkflowStore = "custom-workflows";
    const string SubjectStore = "custom-subjects";
    const string Subject = "same-id";
    const string Run = "invoice-run";
    const string Wait = "invoice-wait";
    static readonly WorkflowScope _scope = "mapped/tenant-a";
    static readonly WorkflowActor _actor = "approver";
    static readonly Lazy<Assembly> _application = new(Compile);

    [Theory]
    [InlineData("Controller", false, false, "STAGE-ESM-012")]
    [InlineData("Controller", true, true, "STAGE-ESM-012")]
    [InlineData("IsController", true, false, "STAGE-LIFECYCLE-010")]
    public void should_refuse_unsupported_approvals(string approver, bool onboarded, bool timed, string code)
    {
        var plan = Plan(Source(approver, onboarded, timed));
        Assert.False(plan.Success);
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData(Tenant, "Reader")]
    [InlineData(OtherTenant, "Controller")]
    public async Task should_deny_approvals_without_the_persona_grant_in_the_selected_tenant(string grantTenant, string persona)
    {
        var (tenants, principals) = Caller(grantTenant, persona);
        var policy = Create<IAuthorizationPolicy>("CollectApproveApprovalPolicy", tenants);
        var stores = Substitute.For<IStateMachineEventStores>();
        var workflows = Substitute.For<IWorkflows>();

        Assert.False(await policy.IsAuthorized(new(principals.Current!, Command().GetType(), Command()), CancellationToken.None));
        Assert.NotNull(await Decide(workflows, stores, tenants, principals));
        Assert.Empty(await Pending(stores, tenants, principals));
        Assert.Empty(stores.ReceivedCalls());
        Assert.Empty(workflows.ReceivedCalls());
    }

    [Theory]
    [InlineData(DecisionReceiptOutcome.Accepted, false, null)]
    [InlineData(DecisionReceiptOutcome.Conflict, false, "WorkflowApprovalConflict")]
    [InlineData(DecisionReceiptOutcome.Conflict, true, "WorkflowApprovalExpired")]
    public async Task should_resolve_the_wait_in_the_configured_scope_and_report_its_receipt(DecisionReceiptOutcome outcome, bool expired, string? refusal)
    {
        var (tenants, principals) = Caller(Tenant, "Controller");
        var stores = StoresWithWaitingApprovals((Wait, Run, Subject));
        var workflows = Substitute.For<IWorkflows>();
        var run = Substitute.For<IWorkflowRun, IWorkflowRunReceipts>();
        workflows.GetRun(_scope, Run).Returns(run);
        var outlet = outcome == DecisionReceiptOutcome.Conflict ? WellKnownOutlets.Rejected : WellKnownOutlets.Approved;
        var winner = new RecordedDecision(DecisionRequestId.None, _actor, WorkflowNodeOutcomeStatus.Succeeded, expired ? WellKnownOutlets.Expired : outlet, WorkflowData.Empty);
        ((IWorkflowRunReceipts)run).ResolveWait(Wait, WellKnownOutlets.Approved, WorkflowData.Empty, _actor, DecisionRequestId.None)
            .Returns(new DecisionReceipt(outcome, DecisionRequestId.None, winner));

        var result = await Decide(workflows, stores, tenants, principals);

        Assert.Single(await Pending(stores, tenants, principals));
        Assert.Equal(refusal, result?.ReasonDetail);
        Assert.Equal(refusal is null, result is null);
        await stores.Received(2).Get(WorkflowStore, Tenant);
        workflows.Received(1).GetRun(_scope, Run);
    }

    [Fact]
    public async Task should_list_the_run_and_wait_of_each_run_waiting_for_the_same_subject()
    {
        var (tenants, principals) = Caller(Tenant, "Controller");
        var stores = StoresWithWaitingApprovals(("wait-1", "run-1", Subject), ("wait-2", "run-2", Subject));

        var pending = await Pending(stores, tenants, principals);
        var approvals = pending.Cast<object>().Select(approval => (
            Run: (string)approval.GetType().GetProperty("Run")!.GetValue(approval)!,
            Wait: (string)approval.GetType().GetProperty("Wait")!.GetValue(approval)!));

        (string Run, string Wait)[] expected = [("run-1", "wait-1"), ("run-2", "wait-2")];
        Assert.Equal(expected, approvals.OrderBy(approval => approval.Run, StringComparer.Ordinal));
    }

    [Fact]
    public async Task should_refuse_a_subject_with_two_waiting_runs_without_deciding_either()
    {
        var (tenants, principals) = Caller(Tenant, "Controller");
        var stores = StoresWithWaitingApprovals(("wait-1", "run-1", Subject), ("wait-2", "run-2", Subject));
        var workflows = Substitute.For<IWorkflows>();

        var result = await Decide(workflows, stores, tenants, principals);

        Assert.Equal("WorkflowApprovalAmbiguous", result?.ReasonDetail);
        Assert.Empty(workflows.ReceivedCalls());
    }

    [Theory]
    [InlineData(DecisionReceiptOutcome.Accepted, null)]
    [InlineData(DecisionReceiptOutcome.Conflict, "WorkflowApprovalConflict")]
    public async Task should_decide_only_the_selected_wait_of_a_subject_with_two_waiting_runs(DecisionReceiptOutcome outcome, string? refusal)
    {
        var (tenants, principals) = Caller(Tenant, "Controller");
        var stores = StoresWithWaitingApprovals(("wait-1", "run-1", Subject), ("wait-2", "run-2", Subject));
        var workflows = Substitute.For<IWorkflows>();
        var run = Substitute.For<IWorkflowRun, IWorkflowRunReceipts>();
        var receipts = (IWorkflowRunReceipts)run;
        workflows.GetRun(_scope, "run-2").Returns(run);
        var outlet = outcome == DecisionReceiptOutcome.Conflict ? WellKnownOutlets.Rejected : WellKnownOutlets.Approved;
        var winner = new RecordedDecision(DecisionRequestId.None, _actor, WorkflowNodeOutcomeStatus.Succeeded, outlet, WorkflowData.Empty);
        receipts.ResolveWait("wait-2", WellKnownOutlets.Approved, WorkflowData.Empty, _actor, DecisionRequestId.None)
            .Returns(new DecisionReceipt(outcome, DecisionRequestId.None, winner));

        var result = await Decide(workflows, stores, tenants, principals, "wait-2");

        Assert.Equal(refusal, result?.ReasonDetail);
        Assert.Equal(refusal is null, result is null);
        workflows.Received(1).GetRun(_scope, "run-2");
        workflows.DidNotReceive().GetRun(_scope, "run-1");
        await receipts.Received(1).ResolveWait("wait-2", WellKnownOutlets.Approved, WorkflowData.Empty, _actor, DecisionRequestId.None);
    }

    [Theory]
    [InlineData("wait-3")]
    [InlineData("unknown")]
    public async Task should_refuse_a_wait_that_is_not_waiting_for_the_subject(string wait)
    {
        var (tenants, principals) = Caller(Tenant, "Controller");
        var stores = StoresWithWaitingApprovals(("wait-1", "run-1", Subject), ("wait-2", "run-2", Subject), ("wait-3", "run-3", "another-subject"));
        var workflows = Substitute.For<IWorkflows>();

        var result = await Decide(workflows, stores, tenants, principals, wait);

        Assert.NotNull(result);
        Assert.Null(result.ReasonDetail);
        Assert.Empty(workflows.ReceivedCalls());
    }

    [Fact]
    public async Task should_read_a_decision_subject_from_the_namespace_mapped_from_the_run_scope()
    {
        var stores = Substitute.For<IStateMachineEventStores>();
        var store = Substitute.For<IEventStore>();
        var reads = Substitute.For<IReadModels>();
        stores.Get(SubjectStore, Tenant).Returns(store);
        store.ReadModels.Returns(reads);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Cratis:Chronicle:EventStore"] = SubjectStore }).Build();
        var performer = Create<IWorkflowNodePerformer>("DecideCollectCheck", stores, RoutingOptions(), config);
        typeof(when_rendering_a_decision_and_a_persona_approval).GetMethod(nameof(SetUpSubject), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(Generated("Invoice")).Invoke(null, [reads]);

        var input = new WorkflowData("""{"trigger":{"subject":{"id":"same-id"}}}""");
        var invocation = new WorkflowNodeInvocation(new(_scope, Run), NodeExecutionKey.RootOf("Check"), default!, default!, default!, input, []);
        var outcome = await performer.Perform(invocation, CancellationToken.None);

        Assert.Equal(WorkflowNodeOutcomeStatus.Succeeded, outcome.Status);
        Assert.Equal("chase", outcome.Outlet.Value);
        await stores.Received(1).Get(SubjectStore, Tenant);
    }

    static void SetUpSubject<T>(IReadModels reads)
    {
        var model = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
        typeof(T).GetProperty("Overdue")!.SetValue(model, true);
        reads.GetInstanceById<T>(Subject).Returns(model);
    }

    static IStateMachineEventStores StoresWithWaitingApprovals(params (string Wait, string Run, string Subject)[] approvals)
    {
        var stores = Substitute.For<IStateMachineEventStores>();
        var store = Substitute.For<IEventStore>();
        var reads = Substitute.For<IReadModels>();
        stores.Get(WorkflowStore, Tenant).Returns(store);
        store.ReadModels.Returns(reads);
        reads.GetInstances<OpenWorkflowWait>().Returns([.. approvals.Select(approval =>
            new OpenWorkflowWait(approval.Wait, approval.Run, NodeExecutionKey.RootOf("Approve"), WaitKind.Approval, default!, default!, WaitDeadline.None))]);
        reads.GetInstances<WorkflowRun>().Returns([.. approvals.Select(approval =>
            new WorkflowRun(approval.Run, "Collect", default!, default!, new("Invoice", approval.Subject), default!, WorkflowRunStatus.Waiting, default, default, null))]);
        return stores;
    }

    static object Command(string? wait = null) => Create<object>("DecideCollectApproveApproval", Subject, true, wait!);

    static Task<ValidationResult?> Decide(IWorkflows workflows, IStateMachineEventStores stores, ITenantIdAccessor tenants, ICurrentPrincipalAccessor principals, string? wait = null) =>
        (Task<ValidationResult?>)Generated("DecideCollectApproveApproval").GetMethod("Handle")!.Invoke(Command(wait), [workflows, stores, RoutingOptions(), tenants, principals])!;

    static async Task<System.Collections.IEnumerable> Pending(IStateMachineEventStores stores, ITenantIdAccessor tenants, ICurrentPrincipalAccessor principals)
    {
        var task = (Task)Generated("PendingWorkflowApproval").GetMethod("Pending")!.Invoke(null, [stores, RoutingOptions(), tenants, principals])!;
        await task;
        return (System.Collections.IEnumerable)task.GetType().GetProperty("Result")!.GetValue(task)!;
    }

    static (ITenantIdAccessor Tenants, ICurrentPrincipalAccessor Principals) Caller(string grantTenant, string persona)
    {
        var tenants = Substitute.For<ITenantIdAccessor>();
        tenants.Current.Returns(new TenantId(Tenant));
        var principals = Substitute.For<ICurrentPrincipalAccessor>();
        var incoming = new ClaimsPrincipal(new ClaimsIdentity([new(ClaimTypes.Name, "approver"), new(ClaimTypes.Role, "Controller")], "GitHub"));
        var principal = (ClaimsPrincipal)Generated("MemberPersonaClaims").GetMethod("Scope")!.Invoke(null, [incoming, grantTenant, new[] { persona }])!;
        principals.Current.Returns(principal);
        return (tenants, principals);
    }

    static IOptions<EventSourcedWorkflowsOptions> RoutingOptions() => Options.Create(new EventSourcedWorkflowsOptions
    {
        EventStore = WorkflowStore,
        ScopeFor = tenant => new($"mapped/{tenant.Value}"),
        NamespaceFor = scope => new(scope.Value["mapped/".Length..])
    });

    static T Create<T>(string name, params object[] args) => (T)Activator.CreateInstance(Generated(name), args)!;

    static Type Generated(string name) => _application.Value.GetTypes().Single(type => type.Name == name);

    static Assembly Compile()
    {
        var plan = Plan(Source("Controller", onboarded: true, timed: false));
        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics.Select(diagnostic => $"{diagnostic.Code}: {diagnostic.Message}")));
        var sources = plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) &&
            artifact.RelativePath != "Program.cs" &&
            artifact.RelativePath != "GeneratedAuthentication/Authentication.cs" &&
            (!artifact.RelativePath.StartsWith("GeneratedOnboarding/", StringComparison.Ordinal) || artifact.RelativePath == "GeneratedOnboarding/MemberPersonaClaims.cs"))
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan())));

        // Exercise the actual grant scoping and checks without starting the onboarding application and email transport.
        const string provisioningProbe = """
            namespace Invoices.GeneratedOnboarding;
            public static class Provisioning
            {
                public static Task<IReadOnlyList<string>> PersonasOf(global::Cratis.Chronicle.IChronicleClient client, IConfiguration config, string tenant, global::Invoices.GeneratedAuthentication.MemberIdentity member) => throw new NotSupportedException();
            }
            """;
        return RenderedOutput.Load(sources.Append(new("ProvisioningProbe.cs", provisioningProbe)), clientOnly: true);
    }

    static string Source(string approver, bool onboarded, bool timed)
    {
        const string authentication = "authentication\n  provider GitHub\n";
        const string onboarding = "onboarding\n  invite tenant as Controller\n";
        const string reader = "policy IsReader\n  require role \"Reader\"\npersona Reader\n  policy IsReader\n";
        var source = authentication + (onboarded ? onboarding : string.Empty) + reader + a_lifecycle_source.RenderableSource;
        const string pause = "  wait Pause for 2 days\n    resumed -> Await";
        Assert.Contains(pause, source, StringComparison.Ordinal);
        var expiry = timed ? " expires after 1 day" : string.Empty;
        source = source.Replace(pause, "  wait Pause for 2 days\n    resumed -> Check\n  decide Check when overdue == true\n    \"chase\" -> Await\n    \"settled\" -> Done\n  approval Approve by " + approver + expiry + "\n    approved -> Write\n    rejected -> Done\n    expired -> Write", StringComparison.Ordinal);
        return source.Replace("failed -> Done\n  wait Pause", "failed -> Approve\n  wait Pause", StringComparison.Ordinal);
    }

    static ArtifactRenderPlan Plan(string source)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("InvoiceModel"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("invoices"), "invoices", "Invoices.play", source);
        var compilation = new SemanticModelCompiler().Compile("InvoiceModel", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join("; ", compilation.Diagnostics.Select(_ => $"{_.Code}: {_.Message}")));
        return new CratisArtifactRenderPlanner().Plan(new(
            compilation.Value!.Model,
            SemanticExecutionPlan.Compile(compilation.Value.Model, []).Plan!,
            CratisRendering.WithRealization(CratisRendering.CreateProfile(compilation.Value.Model.Application.Name, new("InvoiceApp", "Invoices")), compilation.Value),
            new(ArtifactRenderScopeKind.Application, compilation.Value.Model.Application.Id)));
    }
}
