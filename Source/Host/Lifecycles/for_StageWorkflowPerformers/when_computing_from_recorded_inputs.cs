// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Choreography.Workflows;
using Cratis.Choreography.Workflows.Adapters;
using Cratis.Choreography.Workflows.Contracts;
using Cratis.Choreography.Workflows.Definitions;
using Cratis.Choreography.Workflows.Triggers;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Lifecycles;
using Cratis.Stage.Host.Lifecycles.given;
using Xunit;

namespace Cratis.Stage.Host.Lifecycles.for_StageWorkflowPerformers;

public class when_computing_from_recorded_inputs
{
    [Theory]
    [InlineData("valid")]
    [InlineData("outlet")]
    [InlineData("missing")]
    [InlineData("extra")]
    [InlineData("duplicate")]
    [InlineData("diagnostic")]
    public async Task should_only_route_a_valid_result_and_never_disclose_worker_text(string variation)
    {
        const string Sensitive = "body /private/path and personal data";
        var loaded = await a_compute_workflow.Load();
        var score = a_compute_workflow.Field("score", SemanticValue.Number(7));
        var reason = a_compute_workflow.Field("reason", SemanticValue.Text("late"));
        await using var bodies = a_compute_workflow.Bodies(loaded, _ => variation switch
        {
            "outlet" => a_compute_workflow.Reply("unexpected", score, reason),
            "missing" => a_compute_workflow.Reply("review", score),
            "extra" => a_compute_workflow.Reply("review", score, reason, score),
            "duplicate" => a_compute_workflow.Reply("review", score, score),
            "diagnostic" => new("faulted", Diagnostic: Sensitive),
            _ => a_compute_workflow.Reply("review", score, reason)
        });

        var (performer, invocation) = SetUp(loaded.Plan, bodies);
        var outcome = await performer.Perform(invocation, CancellationToken.None);
        if (variation == "valid")
        {
            Assert.Equal(WorkflowNodeOutcomeStatus.Succeeded, outcome.Status);
            Assert.Equal("review", outcome.Outlet.Value);
            using var output = JsonDocument.Parse(outcome.Output.Value);
            Assert.Equal(7, output.RootElement.GetProperty("score").GetInt32());
        }
        else
        {
            Assert.Equal(WorkflowNodeOutcomeStatus.Failed, outcome.Status);
            Assert.DoesNotContain("/private/path", outcome.Reason.Value, StringComparison.Ordinal);
            Assert.DoesNotContain("personal data", outcome.Reason.Value, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task should_reuse_the_recorded_subject_trigger_and_occurrence_for_a_retry()
    {
        var loaded = await a_compute_workflow.Load(change: source => a_compute_workflow.WithEventNote(source, "String optional"));
        var observed = new List<BodyEvaluationRequest>();
        await using var bodies = a_compute_workflow.Bodies(loaded, input =>
        {
            observed.Add(input);
            return a_compute_workflow.Reply("review", a_compute_workflow.Field("score", SemanticValue.Number(7)), a_compute_workflow.Field("reason", SemanticValue.Text("late")));
        });
        var (first, invocation) = SetUp(loaded.Plan, bodies, "recorded");
        var before = await first.Perform(invocation, CancellationToken.None);
        var (retry, _) = SetUp(loaded.Plan, bodies);
        var after = await retry.Perform(invocation with { Attempt = new(2) }, CancellationToken.None);

        Assert.Equal(WorkflowNodeOutcomeStatus.Succeeded, after.Status);
        Assert.Equal(before.Output, after.Output);
        Assert.All(observed, input =>
        {
            Assert.Equal(SemanticValue.Text("sent"), Assert.Single(Assert.IsType<SemanticCompositeValue>(SemanticValueWire.Read(input.Members["Subject"])).Properties).Value);
            Assert.Equal(SemanticValue.Text("recorded"), Assert.Single(Assert.IsType<SemanticCompositeValue>(SemanticValueWire.Read(input.Members["Trigger"])).Properties).Value);
            Assert.Equal(SemanticValue.Text("1970-01-01T00:00:00.0000000+00:00"), SemanticValueWire.Read(input.Members["Occurred"]));
            Assert.IsType<SemanticNullValue>(SemanticValueWire.Read(input.Members["Tenant"]));
        });
        Assert.Equal(2, observed.Count);
    }

    [Fact]
    public async Task should_fail_without_running_the_body_for_a_recorded_event_the_workflow_is_not_triggered_by()
    {
        const string Foreign = "another-contract";
        var loaded = await a_compute_workflow.Load();
        var called = false;
        await using var bodies = a_compute_workflow.Bodies(loaded, _ =>
        {
            called = true;
            return a_compute_workflow.Reply("review", a_compute_workflow.Field("score", SemanticValue.Number(7)), a_compute_workflow.Field("reason", SemanticValue.Text("late")));
        });
        var (performer, invocation) = SetUp(loaded.Plan, bodies, change: recorded => recorded with { EventContract = Foreign });

        var outcome = await performer.Perform(invocation, CancellationToken.None);

        outcome.Status.ShouldEqual(WorkflowNodeOutcomeStatus.Failed);
        outcome.Reason.Value.Contains(Foreign, StringComparison.Ordinal).ShouldBeFalse();
        called.ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task should_refuse_compute_without_a_worker_or_when_state_entry_cannot_supply_the_event(bool fromEntry)
    {
        var loaded = await a_compute_workflow.Load(fromEntry);
        await using var bodies = fromEntry ? a_compute_workflow.Bodies(loaded, _ => throw new InvalidOperationException("A refused workflow cannot call its worker.")) : null;
        var refusal = Assert.Single(LifecycleAdmission.ForRuntime(loaded.Plan, bodies), refusal => refusal.Owner == a_compute_workflow.Workflow && refusal.Code == LifecycleCodes.ComputeNode);
        if (fromEntry) Assert.Contains("InvoiceLifecycle", refusal.Message, StringComparison.Ordinal);
        var key = new WorkflowKey(StageLifecycleEffects.Scope, new(a_compute_workflow.Workflow));
        Assert.Null(await StageWorkflowDefinitions.For(loaded.Plan, bodies: bodies).GetActive(key));
    }

    [Theory]
    [InlineData(BodyDiagnostics.ExceededTime, "exceeded its time limit")]
    [InlineData(BodyDiagnostics.ExceededMemory, "exceeded its memory limit")]
    public async Task should_name_an_exceeded_worker_limit_without_worker_text(string code, string reason)
    {
        var loaded = await a_compute_workflow.Load();
        await using var bodies = a_compute_workflow.Bodies(loaded, _ => new("faulted", Diagnostic: BodyDiagnostics.Format(code, "body /private/path")));
        var (performer, invocation) = SetUp(loaded.Plan, bodies);
        var outcome = await performer.Perform(invocation, CancellationToken.None);
        outcome.Status.ShouldEqual(WorkflowNodeOutcomeStatus.Failed);
        outcome.Reason.Value.Contains(reason, StringComparison.Ordinal).ShouldBeTrue();
        outcome.Reason.Value.Contains("/private/path", StringComparison.Ordinal).ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task should_only_pass_on_a_cancellation_the_engine_asked_for(bool requested)
    {
        var loaded = await a_compute_workflow.Load();
        using var cancellation = new CancellationTokenSource();
        await using var bodies = a_compute_workflow.Bodies(loaded, _ =>
        {
            if (requested) cancellation.Cancel();
            throw new OperationCanceledException();
        });
        var (performer, invocation) = SetUp(loaded.Plan, bodies);
        if (requested)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => performer.Perform(invocation, cancellation.Token));
        }
        else
        {
            (await performer.Perform(invocation, cancellation.Token)).Status.ShouldEqual(WorkflowNodeOutcomeStatus.Failed);
        }
    }

    [Fact]
    public async Task should_refuse_a_manual_start_for_an_event_compute_workflow()
    {
        var loaded = await a_compute_workflow.Load();
        await using var bodies = a_compute_workflow.Bodies(loaded, _ => throw new InvalidOperationException("A refused start cannot call its worker."));
        var key = new WorkflowKey(StageLifecycleEffects.Scope, new(a_compute_workflow.Workflow));
        var active = await StageWorkflowDefinitions.For(loaded.Plan, bodies: bodies).GetActive(key);
        var definition = Assert.IsType<WorkflowDefinitionSnapshot>(active);
        var trigger = new WorkflowTrigger(
            WorkflowTriggerKind.Manual,
            new("manual"),
            new("request"),
            new(new("Invoice"), new("private identifier")),
            WorkflowContractReference.Any,
            new("{}"),
            [],
            new("invoice"),
            new("request"),
            new("actor"),
            DateTimeOffset.UnixEpoch);
        var refusal = Assert.Single(await new StageComputeStartAdmission(loaded.Plan).Check(key, definition, trigger));
        Assert.DoesNotContain("private identifier", refusal.Value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("subject")]
    [InlineData("event")]
    [InlineData("ability")]
    [InlineData("result")]
    public async Task should_refuse_compute_over_protected_values(string position)
    {
        var loaded = await a_compute_workflow.Load(change: source =>
        {
            var declared = source.Replace("concept InvoiceId : Uuid\n", "concept InvoiceId : Uuid\nconcept Note : String pii\n", StringComparison.Ordinal);
            return position switch
            {
                "subject" => declared.Replace("  sku String\n", "  sku Note\n", StringComparison.Ordinal),
                "event" => a_compute_workflow.WithEventNote(declared, "Note optional"),
                "ability" => declared.Replace("    score Int\n\n", "    score Int\n    returns\n      ticket Note\n\n", StringComparison.Ordinal),
                _ => declared.Replace("reason String\n", "reason Note\n", StringComparison.Ordinal)
            };
        });
        await using var bodies = a_compute_workflow.Bodies(loaded, _ => throw new InvalidOperationException("A refused workflow cannot call its worker."));
        var refusal = Assert.Single(LifecycleAdmission.ForRuntime(loaded.Plan, bodies), refusal => refusal.Owner == a_compute_workflow.Workflow && refusal.Code == LifecycleCodes.ComputeNode);
        refusal.Message.Contains("personal data or secrets", StringComparison.Ordinal).ShouldBeTrue();
        var key = new WorkflowKey(StageLifecycleEffects.Scope, new(a_compute_workflow.Workflow));
        (await StageWorkflowDefinitions.For(loaded.Plan, bodies: bodies).GetActive(key)).ShouldBeNull();
    }

    [Theory]
    [InlineData("invoice", true)]
    [InlineData("another invoice", false)]
    public async Task should_admit_a_recorded_start_only_for_its_own_subject(string subject, bool admitted)
    {
        var loaded = await a_compute_workflow.Load();
        await using var bodies = a_compute_workflow.Bodies(loaded, _ => throw new InvalidOperationException("Admission cannot call the worker."));
        var key = new WorkflowKey(StageLifecycleEffects.Scope, new(a_compute_workflow.Workflow));
        var definition = Assert.IsType<WorkflowDefinitionSnapshot>(await StageWorkflowDefinitions.For(loaded.Plan, bodies: bodies).GetActive(key));
        var recorded = Record(loaded.Plan);
        var trigger = new WorkflowTrigger(
            WorkflowTriggerKind.Signal,
            new("stage"),
            new("request"),
            new(new("Invoice"), new(subject)),
            new WorkflowContractReference(recorded.EventContract!, recorded.EventRevision!.Value),
            new(JsonSerializer.Serialize(new Dictionary<string, WorkflowComputeSnapshot> { [WorkflowComputeSnapshot.Member] = recorded })),
            [],
            new("invoice"),
            new("request"),
            new("actor"),
            DateTimeOffset.UnixEpoch);
        var rejections = await new StageComputeStartAdmission(loaded.Plan).Check(key, definition, trigger);
        rejections.Any().ShouldEqual(!admitted);
    }

    static WorkflowComputeSnapshot Record(SemanticExecutionPlan plan, string? note = null)
    {
        var workflow = plan.Model.Application.Workflows.Single(candidate => candidate.Name == a_compute_workflow.Workflow);
        var key = SemanticValue.Text("invoice");
        var status = plan.ReadModels[workflow.Subject].Properties.Single(property => property.Name == "status");
        var sent = plan.Events.Values.Single(contract => contract.Name == "InvoiceSent");
        SemanticPropertyValue[] values = note is null ? [] : [new(sent.Properties.Single(property => property.Name == "note").Id, SemanticValue.Text(note))];
        var fact = new SemanticFact(sent.Id, key, [.. values]) { Occurred = DateTimeOffset.UnixEpoch };
        return WorkflowComputeSnapshot.Record(plan, workflow, key, [new(status.Id, SemanticValue.Text("sent"))], fact);
    }

    static (IWorkflowNodePerformer Performer, WorkflowNodeInvocation Invocation) SetUp(SemanticExecutionPlan plan, SemanticBodyExecution bodies, string? note = null, Func<WorkflowComputeSnapshot, WorkflowComputeSnapshot>? change = null)
    {
        var workflow = plan.Model.Application.Workflows.Single(candidate => candidate.Name == a_compute_workflow.Workflow);
        var capability = WorkflowGraphSpecs.ComputeCapability(workflow.Name, a_compute_workflow.Node);
        var performer = new StageWorkflowPerformers(plan, () => throw new InvalidOperationException("No live subject is available to compute."), bodies).For(new(capability, 1))!;
        var recorded = Record(plan, note);
        if (change is not null) recorded = change(recorded);
        var payload = JsonSerializer.Serialize(new { trigger = new { payload = new Dictionary<string, WorkflowComputeSnapshot> { [WorkflowComputeSnapshot.Member] = recorded } }, nodes = new { } });
        return (performer, new(new(new("Default"), new("run")), new(new(a_compute_workflow.Node), new("root"), 1), new(1), new("key"), new("{}"), new(payload), []));
    }
}
