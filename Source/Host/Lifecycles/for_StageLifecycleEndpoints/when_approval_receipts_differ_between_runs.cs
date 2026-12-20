// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows;
using Cratis.Choreography.Workflows.Contracts;
using Cratis.Choreography.Workflows.Runs;
using Cratis.Choreography.Workflows.Runs.Coordination;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Cratis.Stage.Host.Lifecycles.for_StageLifecycleEndpoints;

public class when_approval_receipts_differ_between_runs
{
    [Theory]
    [InlineData(DecisionReceiptOutcome.Accepted, DecisionReceiptOutcome.Conflict)]
    [InlineData(DecisionReceiptOutcome.Conflict, DecisionReceiptOutcome.Accepted)]
    [InlineData(DecisionReceiptOutcome.AlreadyDecided, DecisionReceiptOutcome.Conflict)]
    public void should_answer_conflict_whichever_run_is_decided_first(DecisionReceiptOutcome first, DecisionReceiptOutcome second)
    {
        var result = StageLifecycleEffects.Combine(StageLifecycleEffects.Combine(ApprovalResult.NotWaiting, first), second);
        Assert.Equal(StatusCodes.Status409Conflict, ((IStatusCodeHttpResult)StageLifecycleEndpoints.Respond(result)).StatusCode);
    }
}
