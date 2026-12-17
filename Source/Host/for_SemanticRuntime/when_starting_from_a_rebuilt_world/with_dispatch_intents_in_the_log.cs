// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_starting_from_a_rebuilt_world;

public class with_dispatch_intents_in_the_log : a_log_holding_dispatch_intents
{
    void Establish()
    {
        _log.Records.AddRange([_first.Facts.Single(), null, null]);
        _runtime = new SemanticRuntime(_runtime.Plan, _log, () => new SemanticRebuiltWorld(_first.World, 2)) { FactReader = _log };
    }

    async Task Because() => await Register(_runtime, NextProjectId);

    [Fact] void should_append_against_the_record_tail() => Assert.Equal([2UL], _log.ExpectedTails);
    [Fact] void should_keep_the_session_healthy() => Assert.Null(((ISemanticRuntimeStatus)_runtime).FaultReason);
}
