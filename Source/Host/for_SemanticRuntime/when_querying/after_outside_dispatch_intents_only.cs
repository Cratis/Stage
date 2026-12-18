// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_querying;

public class after_outside_dispatch_intents_only : a_log_holding_dispatch_intents
{
    SemanticExecutionResult _query = null!;

    void Establish()
    {
        _log.Records.AddRange([null, null]);
        _runtime = new SemanticRuntime(_runtime.Plan, _log, SemanticWorld.Empty) { FactReader = _log };
    }

    async Task Because()
    {
        _query = await _runtime.Query(_runtime.Plan.Queries.Values.Single(), SemanticValue.Text(ProjectId), new ClaimsPrincipal());
        await Register(_runtime, NextProjectId);
    }

    [Fact] void should_leave_the_world_unchanged() => Assert.Empty(Assert.IsType<SemanticAccepted>(_query).World.Facts);
    [Fact] void should_keep_the_session_healthy() => Assert.Null(((ISemanticRuntimeStatus)_runtime).FaultReason);
    [Fact] void should_append_against_the_record_tail() => Assert.Equal([1UL], _log.ExpectedTails);
}
