// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_querying;

public class without_personal_data : a_runtime_with_outside_appends
{
    a_personal_fact_reader _personal = null!;
    a_comparison_clock _clock = null!;
    SemanticExecutionResult _answer = null!;

    async Task Because()
    {
        _personal = new(_log);
        _clock = new();
        using var runtime = new SemanticRuntime(_runtime.Plan, _log, SemanticWorld.Empty) { FactReader = _log, PersonalFacts = _personal, ComparisonTime = _clock };
        using var subscription = runtime.Subscribe(() => { });
        await runtime.Query(_query, ProjectKey, new ClaimsPrincipal());
        _clock.Advance(TimeSpan.FromMinutes(1));
        _answer = await runtime.Query(_query, ProjectKey, new ClaimsPrincipal());
    }

    [Fact] void should_answer() => _answer.ShouldBeOfExactType<SemanticAccepted>();
    [Fact] void should_not_read_the_stored_values_again() => _personal.Reads.ShouldEqual(0);
    [Fact] void should_not_set_a_timer() => _clock.TimersCreated.ShouldEqual(0);
}
