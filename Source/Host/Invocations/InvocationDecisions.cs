// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows;
using Cratis.Choreography.Workflows.Adapters;
using Cratis.Choreography.Workflows.Contracts;
using Cratis.Choreography.Workflows.Graphs;
using Cratis.Choreography.Workflows.Runs;
using Cratis.Choreography.Workflows.Runs.Coordination;
using Cratis.DependencyInjection;

namespace Cratis.Stage.Host.Invocations;

/// <summary>
/// Decides and reads the outcome of an invocation through the receipts of its run, so concurrent deciders act on the one decision the run recorded,
/// and settles the ledger from that recorded winner.
/// </summary>
/// <param name="services">The services, which resolve the workflow engine on first use: the engine itself resolves the performers that use these decisions.</param>
/// <param name="grains">The grain factory.</param>
[IgnoreConvention]
public sealed class InvocationDecisions(IServiceProvider services, IGrainFactory grains)
{
    /// <summary>
    /// The reason an invocation ends with when no answer arrived in time.
    /// </summary>
    internal const string ExpiredReason = "No answer arrived before the invocation expired.";

    /// <summary>
    /// Takes an answer for the wait of the invocation.
    /// </summary>
    /// <param name="record">The invocation.</param>
    /// <param name="outlet">The outlet the answer takes.</param>
    /// <param name="payload">What the answer carries, as JSON.</param>
    /// <param name="actor">Who answered.</param>
    /// <returns>The receipt, which names the decision that won.</returns>
    public Task<DecisionReceipt> Answer(InvocationRecord record, string outlet, string payload, string actor)
    {
        var key = WorkflowRunKey.Parse(record.Run);
        var execution = NodeExecutionKey.Parse(record.Execution);
        return grains.GetGrain<IWorkflowRunReceipts>(record.Run)
            .ResolveWait(WaitHandling.WaitIdFor(key.Run, execution), new OutletName(outlet), new WorkflowData(payload), new WorkflowActor(actor), NewRequest());
    }

    /// <summary>
    /// Takes the outcome an operator found out for the stopped execution of the invocation.
    /// </summary>
    /// <param name="record">The invocation.</param>
    /// <param name="chosen">The outcome chosen.</param>
    /// <param name="actor">Who reconciled it.</param>
    /// <returns>The receipt, which names the decision that won.</returns>
    public Task<DecisionReceipt> Reconcile(InvocationRecord record, WorkflowNodeOutcome chosen, string actor) =>
        grains.GetGrain<IWorkflowRunReceipts>(record.Run)
            .Reconcile(NodeExecutionKey.Parse(record.Execution), chosen, new WorkflowActor(actor), NewRequest());

    /// <summary>
    /// Reads the decision the run recorded for the invocation, without making one. The deciding call is only made when the wait or the
    /// execution is already decided, so the run records nothing and answers with the decision that exists.
    /// </summary>
    /// <param name="record">The invocation.</param>
    /// <returns>The recorded decision, or null when none was made.</returns>
    public async Task<RecordedDecision?> WinnerOf(InvocationRecord record)
    {
        if (record.Run.Length == 0 || record.Execution.Length == 0) return null;
        var key = WorkflowRunKey.Parse(record.Run);
        var execution = NodeExecutionKey.Parse(record.Execution);
        var snapshot = await services.GetRequiredService<IWorkflows>().GetRun(key.Scope, key.Run).GetSnapshot();
        var receipts = grains.GetGrain<IWorkflowRunReceipts>(record.Run);
        if (record.Status == InvocationStatus.Suspended)
        {
            var wait = WaitHandling.WaitIdFor(key.Run, execution);
            if (snapshot.OpenWaits.Contains(wait)) return null;
            return (await receipts.ResolveWait(wait, WellKnownOutlets.Resumed, WorkflowData.Empty, WorkflowActor.System, DecisionRequestId.None)).Winner;
        }

        if (record.Status == InvocationStatus.Stopped)
        {
            if (snapshot.Executions.FirstOrDefault(candidate => candidate.Execution == execution) is not { } stopped || stopped.Status == NodeExecutionStatus.ReconciliationRequired) return null;
            return (await receipts.Reconcile(execution, WorkflowNodeOutcome.Failed("settle reads the recorded decision"), WorkflowActor.System, DecisionRequestId.None)).Winner;
        }

        return null;
    }

    /// <summary>
    /// Settles the ledger from a recorded decision. An expired wait is a decision of its own kind: the invocation failed because no answer arrived.
    /// </summary>
    /// <param name="grain">The invocation grain.</param>
    /// <param name="winner">The decision the run recorded.</param>
    /// <returns>The record.</returns>
    public async Task<InvocationRecord> Settle(IInvocationGrain grain, RecordedDecision winner)
    {
        if (winner.Outlet == AbilityDescriptor.ExpiredOutlet)
        {
            return await grain.Expire(ExpiredReason, winner.Actor.Value);
        }

        if (winner.Status == WorkflowNodeOutcomeStatus.Failed)
        {
            return await grain.Settle(AbilityDescriptor.FailedOutlet, winner.Data.Value, winner.Actor.Value);
        }

        return await grain.Settle(winner.Outlet.Value, winner.Data.Value, winner.Actor.Value);
    }

    static DecisionRequestId NewRequest() => new(Guid.NewGuid().ToString("N"));
}
