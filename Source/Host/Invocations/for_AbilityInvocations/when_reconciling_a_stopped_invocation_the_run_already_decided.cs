// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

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

public class when_reconciling_a_stopped_invocation_the_run_already_decided : an_invocation_silo
{
    readonly TaskCompletionSource _paused = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource _settling = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    InvocationStatus _statusBeforeLoser;
    DecisionReceiptOutcome _winnerReceipt;
    InvocationReconciliation _loser;
    InvocationRecord _afterLoser = null!;
    InvocationRecord _settled = null!;

    protected override IEnumerable<AbilityDescriptor> Abilities => [Describe("Pay", EffectClass.Once, "Declined")];

    protected override void Configure(WebApplicationBuilder builder) =>
        builder.Host.ConfigureContainer<IServiceCollection>((_, services) => services.AddSingleton<IWorkflowNodePerformers>(provider =>
            new PausedPerformers(provider.GetRequiredService<AbilityWorkflowPerformers>(), _paused, _settling, _release.Task)));

    async Task Because()
    {
        _backend.Behavior = _ => throw new TimeoutException("no answer");
        var admission = await Invocations.Invoke(new("Slack", "Pay", Origin("event 24", InvocationOriginKind.StateMachineEntry)));
        try
        {
            await _paused.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var stopped = (await Ledger.Get(admission.Record!.Identity))!;
            var key = WorkflowRunKey.Parse(stopped.Run);
            var execution = NodeExecutionKey.Parse(stopped.Execution);
            var run = _app.Services.GetRequiredService<IWorkflows>().GetRun(key.Scope, key.Run);
            var pending = (await run.GetSnapshot()).Executions.Single(candidate => candidate.Execution == execution);
            await run.CompleteNode(execution, pending.Attempt, WorkflowNodeOutcome.Ambiguous(stopped.Reason));

            // Another decider reached the run directly: it records "Declined" while the ledger, held by the performer, is still Stopped.
            var winner = await _app.Services.GetRequiredService<InvocationDecisions>()
                .Reconcile(stopped, WorkflowNodeOutcome.Succeeded("Declined", new WorkflowData("{}")), "bob");
            _winnerReceipt = winner.Outcome;

            // The run now moves to settle the ledger; hold it there so the ledger is observed while still Stopped.
            await _settling.Task.WaitAsync(TimeSpan.FromSeconds(10));
            _statusBeforeLoser = (await Ledger.Get(stopped.Identity))!.Status;

            _loser = await Invocations.Reconcile(stopped.Identity, "failed", string.Empty, "alice");
            _afterLoser = (await Ledger.Get(stopped.Identity))!;
        }
        finally
        {
            _release.TrySetResult();
        }

        await Eventually(() => !_stateMachines.Settlements.IsEmpty, "the state machine to be settled");
        _settled = _stateMachines.Settlements.Single();
    }

    [Fact] void should_exercise_a_ledger_still_stopped() => _statusBeforeLoser.ShouldEqual(InvocationStatus.Stopped);
    [Fact] void should_have_recorded_the_first_decision() => _winnerReceipt.ShouldEqual(DecisionReceiptOutcome.Accepted);
    [Fact] void should_tell_the_late_caller_it_lost() => _loser.ShouldEqual(InvocationReconciliation.Conflict);
    [Fact] void should_settle_the_ledger_with_the_winner_for_the_late_caller() => _afterLoser.Outcome.ShouldEqual("Declined");
    [Fact] void should_continue_the_origin_with_the_winner() => InvocationBranch.Of(_settled).ShouldEqual("Declined");
    [Fact] void should_record_the_winner_as_who_chose() => _settled.DecidedBy.ShouldEqual("bob");
    [Fact] void should_settle_the_origin_once() => _stateMachines.Settlements.Count.ShouldEqual(1);

    sealed class PausedPerformers(IWorkflowNodePerformers inner, TaskCompletionSource paused, TaskCompletionSource settling, Task release) : IWorkflowNodePerformers
    {
        public IWorkflowNodePerformer? For(CapabilityReference capability) =>
            inner.For(capability) is { } performer ? new PausedPerformer(performer, paused, settling, release) : null;
    }

    sealed class PausedPerformer(IWorkflowNodePerformer inner, TaskCompletionSource paused, TaskCompletionSource settling, Task release) : IWorkflowNodePerformer
    {
        public CapabilityReference Capability => inner.Capability;

        public async Task<WorkflowNodeOutcome> Perform(WorkflowNodeInvocation invocation, CancellationToken cancellationToken)
        {
            if (Capability.Id.Value == SettlePerformer.CapabilityId)
            {
                settling.TrySetResult();
                await release.WaitAsync(cancellationToken);
            }

            var outcome = await inner.Perform(invocation, cancellationToken);
            if (outcome.Status == WorkflowNodeOutcomeStatus.Ambiguous)
            {
                paused.TrySetResult();
                await release.WaitAsync(cancellationToken);
            }

            return outcome;
        }
    }
}
