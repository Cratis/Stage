// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Claims;
using System.Text.Json;
using Cratis.Choreography.Hosting;
using Cratis.Choreography.Workflows;
using Cratis.Choreography.Workflows.Adapters;
using Cratis.Choreography.Workflows.Runs;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Lifecycles.for_LifecycleAdmission.given;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Host.for_StageOrleansConfiguration.given;
using Cratis.Stage.Host.Invocations;
using Cratis.Stage.Host.Invocations.given;
using Cratis.Stage.Host.Lifecycles.given;
using Cratis.Stage.Lifecycles;
using Cratis.Stage.Semantics;
using Orleans.Hosting;
using Xunit;

namespace Cratis.Stage.Host.Lifecycles.for_StageLifecycleHosting;

/// <summary>
/// Runs the invoice lifecycle end to end: the semantic runtime commits facts, the state machine enters Sent, and the Collect
/// workflow runs on a real Orleans silo with in-memory storage until it waits for a payment or an approval.
/// </summary>
public class when_running_a_lifecycle_on_the_silo
{
    static readonly string _fast = a_lifecycle_source.Source.Replace("wait Pause for 2 days", "wait Pause for 1 second", StringComparison.Ordinal);

    [Fact]
    public async Task should_send_the_commands_run_the_workflow_and_resume_it_with_the_payment()
    {
        await using var lifecycle = await Start(_fast);
        await lifecycle.Execute("RegisterInvoice", Register);
        await lifecycle.Execute("MarkInvoiceOverdue");
        await lifecycle.Execute("SendInvoice");

        // Entering Sent sends ChargeFee and starts Collect, whose first action sends ChargeFee again; then a second passes,
        // the overdue invoice is chased once per line, and the run waits for the payment.
        await lifecycle.Eventually(() => lifecycle.Count("InvoiceTagged") == 2 && lifecycle.Count("LateFeeCharged") == 2);
        await lifecycle.Eventually(async () => (await lifecycle.WaitingAt("Collect")).Contains("Await"));
        Assert.Equal(["sent"], [.. await lifecycle.States()]);

        await lifecycle.Execute("PayInvoice");
        await lifecycle.Eventually(() => lifecycle.Count("InvoiceTagged") == 3);
        Assert.Equal(0, lifecycle.Count("InvoiceWrittenOff"));
    }

    [Fact]
    public async Task should_write_the_invoice_off_when_the_payment_never_comes_and_the_approval_is_given()
    {
        await using var lifecycle = await Start(_fast.Replace("expires after 7 days", "expires after 1 second", StringComparison.Ordinal));
        await lifecycle.Execute("RegisterInvoice", Register);
        await lifecycle.Execute("MarkInvoiceOverdue");
        await lifecycle.Execute("SendInvoice");

        await lifecycle.Eventually(async () => (await lifecycle.WaitingAt("Collect")).Contains("Approve"));
        Assert.True(await lifecycle.Decide("Approve", approved: true));
        await lifecycle.Eventually(() => lifecycle.Count("InvoiceWrittenOff") == 1);
    }

    [Fact]
    public async Task should_start_a_workflow_once_from_the_event_that_triggers_it()
    {
        await using var lifecycle = await Start(a_lifecycle_source.RenderableSource);
        await lifecycle.Execute("RegisterInvoice", Register);
        await lifecycle.Execute("MarkInvoiceOverdue");

        // The invoice was never sent, so no state entry can have started a workflow.
        await lifecycle.Eventually(() => lifecycle.Count("InvoiceTagged") == 1);
        Assert.Equal(1, await lifecycle.Runs("Nudge"));
        Assert.Equal(0, await lifecycle.Runs("Collect"));
        Assert.Equal(0, lifecycle.Count("LateFeeCharged"));
    }

    [Fact]
    public async Task should_reject_approval_decisions_for_signal_waits_and_unknown_targets()
    {
        await using var lifecycle = await Start(_fast);
        await lifecycle.Execute("RegisterInvoice", Register);
        await lifecycle.Execute("MarkInvoiceOverdue");
        await lifecycle.Execute("SendInvoice");

        await lifecycle.Eventually(async () => (await lifecycle.WaitingAt("Collect")).Contains("Await"));
        Assert.False(await lifecycle.Decide("Approve", approved: true, workflow: "Nope"));
        Assert.Contains("Await", await lifecycle.WaitingAt("Collect"));
        Assert.False(await lifecycle.Decide("Missing", approved: true));
        Assert.Contains("Await", await lifecycle.WaitingAt("Collect"));
        Assert.False(await lifecycle.Decide("Await", approved: true));
        Assert.Contains("Await", await lifecycle.WaitingAt("Collect"));
        Assert.False(await lifecycle.Decide("Await", approved: false));
        Assert.Contains("Await", await lifecycle.WaitingAt("Collect"));
    }

    [Fact]
    public async Task should_reject_approval_decisions_for_timer_waits()
    {
        await using var lifecycle = await Start(a_lifecycle_source.Source);
        await lifecycle.Execute("RegisterInvoice", Register);
        await lifecycle.Execute("MarkInvoiceOverdue");
        await lifecycle.Execute("SendInvoice");

        await lifecycle.Eventually(async () => (await lifecycle.WaitingAt("Collect")).Contains("Pause"));
        Assert.False(await lifecycle.Decide("Pause", approved: true));
        Assert.Contains("Pause", await lifecycle.WaitingAt("Collect"));
        Assert.False(await lifecycle.Decide("Pause", approved: false));
        Assert.Contains("Pause", await lifecycle.WaitingAt("Collect"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task should_send_the_typed_subject_status_on_state_entry(bool optionalNull)
    {
        await using var lifecycle = await Start(StampSource(optionalNull));
        await lifecycle.Execute("RegisterInvoice", Register);
        await lifecycle.Execute("SendInvoice");

        await lifecycle.Eventually(() => lifecycle.Count("InvoiceStamped") == 1);
        var expected = optionalNull ? SemanticValue.Null : SemanticValue.Text("sent");
        Assert.Equal(expected, lifecycle.StampedStatus());
        Assert.Equal(["sent"], [.. await lifecycle.States()]);
    }

    [Fact]
    public async Task should_route_the_recorded_compute_result_to_the_ability_without_recomputing_on_resume()
    {
        var loaded = await a_compute_workflow.Load();
        var calls = 0;
        await using var bodies = a_compute_workflow.Bodies(loaded, _ =>
        {
            Interlocked.Increment(ref calls);
            return a_compute_workflow.Reply("review", a_compute_workflow.Field("score", SemanticValue.Number(7)), a_compute_workflow.Field("reason", SemanticValue.Text("late")));
        });
        var backend = new ScriptedBackend();
        await using var lifecycle = await Start(loaded.Plan, bodies, backend);
        await lifecycle.Execute("RegisterInvoice", Register);
        await lifecycle.Execute("SendInvoice");
        await lifecycle.Eventually(async () => (await lifecycle.WorkflowRuns(a_compute_workflow.Workflow)).Any(run => run.Status == "Succeeded"));
        await lifecycle.Execute("PayInvoice");
        await lifecycle.ReplayCompletion(a_compute_workflow.Workflow);

        using var input = JsonDocument.Parse(Assert.Single(backend.Calls).Input);
        Assert.Equal(7, input.RootElement.GetProperty("score").GetInt32());
        Assert.Equal(1, Volatile.Read(ref calls));
    }

    static string StampSource(bool optionalNull)
    {
        const string stamp = """
            slice StateChange StampInvoiceSlice
              command StampInvoice
                invoiceId InvoiceId identifier
                status String
                produces InvoiceStamped
                  for invoiceId
                  status = status
              event InvoiceStamped
                status String
        """;
        var source = _fast
            .Replace("    slice StateView InvoiceView", stamp + "\n    slice StateView InvoiceView", StringComparison.Ordinal)
            .Replace("entering invokes ChargeFee", "entering invokes StampInvoice", StringComparison.Ordinal);
        return optionalNull ? source
            .Replace("status String", "status String?", StringComparison.Ordinal)
            .Replace("status    String", "status    String?", StringComparison.Ordinal)
            .Replace("status = \"sent\"", "status = null", StringComparison.Ordinal) : source;
    }

    static void Register(Dictionary<string, JsonElement> payload) =>
        payload["lines"] = JsonSerializer.SerializeToElement(new[] { new { sku = "A" }, new { sku = "B" } });

    static Task<Lifecycle> Start(string source) => Start(a_lifecycle_source.Plan(source));

    static async Task<Lifecycle> Start(SemanticExecutionPlan plan, SemanticBodyExecution? bodies = null, ScriptedBackend? backend = null)
    {
        var log = new a_semantic_fact_log();
        var runtime = log.Runtime(plan, SemanticWorld.Empty);
        var app = await a_local_silo.Start((siloPort, gatewayPort) => Build(plan, runtime, bodies, backend, siloPort, gatewayPort));
        var driver = await StageLifecycleHosting.Start(app.Services, plan, bodies);
        return new(app, runtime, log, plan, driver!);
    }

    static WebApplication Build(SemanticExecutionPlan plan, SemanticRuntime runtime, SemanticBodyExecution? bodies, ScriptedBackend? backend, int siloPort, int gatewayPort)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<ISemanticRuntime>(runtime);
        if (backend is not null)
        {
            builder.Services.AddSingleton<IAbilityCatalog>(new AbilityCatalog([new(new("Collection", "Review", 1), EffectClass.Safe, [], "sha256:review")]));
            builder.Services.AddSingleton<IAbilityBackend>(backend);
        }

        StageLifecycleHosting.Add(builder.Services, plan, bodies);
        builder.Services.AddStageInvocations(builder.Configuration).ComposeWithAbilities();
        builder.AddCratisChoreography(new CratisChoreographyOptions { Clustering = ClusteringMode.Localhost, Storage = GrainStorageMode.InMemory, ClusterId = "lifecycle-spec", ServiceId = "lifecycle-spec", Workflows = true });
        a_local_silo.ListenOn(builder.Services, siloPort, gatewayPort);
        return builder.Build();
    }

    sealed class Lifecycle(WebApplication app, SemanticRuntime runtime, a_semantic_fact_log log, SemanticExecutionPlan plan, LifecycleDriver driver) : IAsyncDisposable
    {
        const string Invoice = a_lifecycle_source.InvoiceId;

        public int Count(string @event) => log.Facts.Count(fact => plan.Events[fact.EventContract].Name == @event);

        public SemanticValue StampedStatus() => log.Facts.Single(fact => plan.Events[fact.EventContract].Name == "InvoiceStamped").Values.Single().Value;

        public async Task Execute(string command, Action<Dictionary<string, JsonElement>>? configure = null)
        {
            var payload = new Dictionary<string, JsonElement> { ["invoiceId"] = JsonSerializer.SerializeToElement(Invoice) };
            configure?.Invoke(payload);
            var semantic = plan.Commands.Values.Single(candidate => candidate.Name == command);
            var result = await runtime.Execute(semantic, payload, new ClaimsPrincipal(), new(DateTimeOffset.UtcNow, "spec", "spec", "spec"), false);
            Assert.IsType<SemanticAccepted>(result);
            await driver.Pump();
        }

        public async Task<IReadOnlyList<string>> WaitingAt(string workflow) =>
            [.. (await Effects.Runs(workflow)).SelectMany(run => run.WaitingAt)];

        public async Task<int> Runs(string workflow) => (await Effects.Runs(workflow)).Count;

        public async Task<IReadOnlyList<string>> States() =>
            [.. (await driver.States(plan.Model.Application.StateMachines.Single())).Select(item => item.State.ToLowerInvariant())];

        public async Task<bool> Decide(string node, bool approved, string workflow = "Collect") => await Effects.Decide(workflow, Invoice, node, approved, "spec") == ApprovalResult.Decided;

        public async Task Eventually(Func<bool> condition) => await Eventually(() => Task.FromResult(condition()));

        public async Task Eventually(Func<Task<bool>> condition)
        {
            var deadline = DateTimeOffset.UtcNow.AddSeconds(45);
            while (!await condition())
            {
                // Build the message only on timeout: the facts are appended concurrently while the silo runs.
                if (DateTimeOffset.UtcNow >= deadline)
                {
                    Assert.Fail($"Timed out. Facts: {string.Join(", ", log.Facts.Select(fact => plan.Events[fact.EventContract].Name))}. Runs: {string.Join(" | ", (await Effects.Runs("Collect")).Select(run => $"{run.Status}: {string.Join(", ", run.Nodes)}"))}");
                }

                await Task.Delay(100);
                await driver.Pump();
            }
        }

        StageLifecycleEffects Effects => app.Services.GetRequiredService<StageLifecycleEffects>();

        public Task<IReadOnlyList<StageWorkflowRun>> WorkflowRuns(string workflow) =>
            app.Services.GetRequiredService<StageLifecycleEffects>().Runs(workflow);

        public async Task ReplayCompletion(string workflow)
        {
            var run = Assert.Single(await WorkflowRuns(workflow));
            var service = app.Services.GetRequiredService<IWorkflows>();
            var grain = service.GetRun(StageLifecycleEffects.Scope, new(run.Run));
            var before = await grain.GetSnapshot();
            var compute = Assert.Single(before.Executions, execution => execution.Execution.Node.Value == a_compute_workflow.Node);
            await app.Services.GetRequiredService<IGrainFactory>().GetGrain<Orleans.Runtime.IManagementGrain>(0).ForceActivationCollection(TimeSpan.Zero);
            await grain.CompleteNode(compute.Execution, compute.Attempt, WorkflowNodeOutcome.Succeeded(new("skip"), new("{}")));
            await grain.Resume();
            var after = await grain.GetSnapshot();
            Assert.Equal(WorkflowRunStatus.Succeeded, after.Status);
            Assert.Equal("review", Assert.Single(after.Executions, execution => execution.Execution == compute.Execution).Outlet.Value);
        }

        public async ValueTask DisposeAsync()
        {
            driver.Dispose();
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
