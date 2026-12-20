// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Choreography.Workflows;
using Cratis.Choreography.Workflows.Adapters;
using Cratis.Choreography.Workflows.Contracts;
using Cratis.Choreography.Workflows.Graphs;
using Cratis.Choreography.Workflows.Runs;
using Cratis.Choreography.Workflows.Runs.Coordination;
using Cratis.Specifications;
using Cratis.Stage.Host.Invocations.given;
using Xunit;

namespace Cratis.Stage.Host.Invocations.for_AbilityInvocations;

public class when_an_answer_loses_to_a_decision_already_recorded : an_invocation_silo
{
    readonly TaskCompletionSource _paused = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    InvocationRecord _settled = null!;
    InvocationRecord _ledgerAfterLoss = null!;
    InvocationAnswer _loser;
    InvocationAnswer _again;
    WorkflowRunSnapshot _snapshot = null!;

    protected override IEnumerable<AbilityDescriptor> Abilities =>
        [Describe("Ask", EffectClass.Idempotent, "approved", "rejected") with { AnswersLater = true, AnswerExpiresAfter = TimeSpan.FromMinutes(5) }];

    protected override void Configure(WebApplicationBuilder builder) =>
        builder.Host.ConfigureContainer<IServiceCollection>((_, services) => services.AddSingleton<IWorkflowNodePerformers>(provider =>
            new HoldSettlePerformers(provider.GetRequiredService<AbilityWorkflowPerformers>(), _paused, _release.Task)));

    async Task Because()
    {
        _backend.Behavior = _ => Task.FromResult<AbilityResult>(new AbilityAccepted());
        var admission = await Invocations.Invoke(new("Slack", "Ask", Origin("event 53", InvocationOriginKind.WorkflowAction), "{}", "Managers"));
        var identity = admission.Record?.Identity ?? throw new InvalidOperationException("The invocation was not admitted.");
        var person = new ClaimsPrincipal(new ClaimsIdentity([new(ClaimTypes.Name, "maria"), new(ClaimTypes.Role, "manager")], "spec"));
        var workflows = _app.Services.GetRequiredService<IWorkflows>();
        try
        {
            IWorkflowRun run = null!;
            NodeExecutionKey execution = default!;
            InvocationRecord waiting = null!;
            await Eventually(
                async () =>
                {
                    waiting = await Ledger.Get(identity) ?? throw new InvalidOperationException("The invocation was not recorded.");
                    if (waiting.Status != InvocationStatus.Suspended || waiting.Execution.Length == 0) return false;
                    var key = WorkflowRunKey.Parse(waiting.Run);
                    run = workflows.GetRun(key.Scope, key.Run);
                    return (await run.GetSnapshot()).OpenWaits.Any();
                },
                "the invocation to wait");
            execution = NodeExecutionKey.Parse(waiting.Execution);

            // Another decider got there first: the engine records "rejected" by bob. The settle node is held, so the ledger still says Suspended.
            var receipts = _app.Services.GetRequiredService<IGrainFactory>().GetGrain<IWorkflowRunReceipts>(waiting.Run);
            var recorded = await receipts.ResolveWait(WaitHandling.WaitIdFor(WorkflowRunKey.Parse(waiting.Run).Run, execution), new OutletName("rejected"), new WorkflowData("{}"), new WorkflowActor("bob"), new DecisionRequestId("bob-1"));
            recorded.Outcome.ShouldEqual(DecisionReceiptOutcome.Accepted);
            await _paused.Task.WaitAsync(TimeSpan.FromSeconds(10));

            _loser = await Invocations.Answer(identity, "approved", """{"note":"late"}""", person);
            _ledgerAfterLoss = await Ledger.Get(identity) ?? throw new InvalidOperationException("The invocation was not recorded.");
        }
        finally
        {
            _release.TrySetResult();
        }

        await Eventually(() => !_workflows.Settlements.IsEmpty, "the workflow to take its outlet");
        _settled = _workflows.Settlements.Single();
        _again = await Invocations.Answer(identity, "approved", "{}", person);
        var settledKey = WorkflowRunKey.Parse(_settled.Run);
        _snapshot = await workflows.GetRun(settledKey.Scope, settledKey.Run).GetSnapshot();
    }

    [Fact] void should_tell_the_loser_a_different_decision_was_recorded() => _loser.ShouldEqual(InvocationAnswer.Conflict);
    [Fact] void should_settle_the_ledger_from_the_recorded_winner_before_returning() => _ledgerAfterLoss.Outcome.ShouldEqual("rejected");
    [Fact] void should_record_the_winner_as_the_decider() => _settled.DecidedBy.ShouldEqual("bob");
    [Fact] void should_not_carry_the_losers_payload() => _settled.Output.ShouldEqual("{}");
    [Fact] void should_continue_the_origin_through_the_winners_outlet() => InvocationBranch.Of(_settled).ShouldEqual("rejected");
    [Fact] void should_deliver_to_the_origin_once() => _workflows.Settlements.Count.ShouldEqual(1);
    [Fact] void should_not_take_a_further_answer() => _again.ShouldEqual(InvocationAnswer.NotWaiting);
    [Fact] void should_leave_the_wait_closed() => _snapshot.OpenWaits.ShouldBeEmpty();
    [Fact] void should_record_no_execution_twice() => _snapshot.Executions.Select(candidate => candidate.Execution).Distinct().Count().ShouldEqual(_snapshot.Executions.Count());

    sealed class HoldSettlePerformers(IWorkflowNodePerformers inner, TaskCompletionSource paused, Task release) : IWorkflowNodePerformers
    {
        public IWorkflowNodePerformer? For(CapabilityReference capability) =>
            inner.For(capability) is { } performer && capability.Id.Value == SettlePerformer.CapabilityId ? new HoldSettle(performer, paused, release) : inner.For(capability);
    }

    sealed class HoldSettle(IWorkflowNodePerformer inner, TaskCompletionSource paused, Task release) : IWorkflowNodePerformer
    {
        public CapabilityReference Capability => inner.Capability;

        public async Task<WorkflowNodeOutcome> Perform(WorkflowNodeInvocation invocation, CancellationToken cancellationToken)
        {
            paused.TrySetResult();
            await release.WaitAsync(cancellationToken);
            return await inner.Perform(invocation, cancellationToken);
        }
    }
}
