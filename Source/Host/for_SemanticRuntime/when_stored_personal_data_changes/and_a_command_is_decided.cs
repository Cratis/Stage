// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_stored_personal_data_changes;

public class and_a_command_is_decided : a_runtime_with_personal_data
{
    SemanticExecutionResult _validation = null!;
    SemanticExecutionResult _former = null!;
    SemanticExecutionResult _current = null!;
    SemanticExecutionResult _comparing = null!;

    async Task Because()
    {
        Store(0, "carol");
        _clock.Advance(Interval);
        _validation = await Execute("Confirm", Caller("alice"), true, ("recordId", "first"), ("note", "agreed"));

        // Changed again, so the command cannot rely on the comparison the validation made.
        Store(0, "dave");
        _clock.Advance(Interval);
        _former = await Execute("Confirm", Caller("carol"), false, ("recordId", "first"), ("note", "agreed"));
        _current = await Execute("Confirm", Caller("dave"), false, ("recordId", "first"), ("note", "agreed"));

        // The command that finds the change is itself allowed by the stored value.
        Store(0, "erin");
        _clock.Advance(Interval);
        _comparing = await Execute("Confirm", Caller("erin"), false, ("recordId", "first"), ("note", "agreed"));
    }

    [Fact] void should_validate_against_the_stored_value() => ((_validation as SemanticRejected)?.Category).ShouldEqual(SemanticRejectionCategory.Unauthorized);
    [Fact] void should_refuse_what_the_stored_value_does_not_allow() => ((_former as SemanticRejected)?.Category).ShouldEqual(SemanticRejectionCategory.Unauthorized);
    [Fact] void should_accept_what_the_stored_value_allows() => _current.ShouldBeOfExactType<SemanticAccepted>();
    [Fact] void should_accept_the_command_that_finds_the_change() => _comparing.ShouldBeOfExactType<SemanticAccepted>();
}
