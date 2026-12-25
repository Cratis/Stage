// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_stored_personal_data_changes;

public class and_an_event_is_received : a_runtime_with_personal_data
{
    string _summaries = null!;

    async Task Because()
    {
        Store(0, string.Empty);
        _clock.Advance(Interval);
        var third = SemanticValue.Text("third");
        var fact = _log.Facts[1];
        var received = fact with { Destination = third, Context = fact.Context is { } context ? context with { EventSource = context.EventSource with { Value = third } } : null };
        await _runtime.Receive(received, new(DateTimeOffset.UnixEpoch, "subject", "name", "user"));
        _summaries = await Summaries();
    }

    [Fact] void should_hold_the_stored_values_and_the_received_event() => _summaries.ShouldEqual("first::one,third:bob:two,second:bob:two");
    [Fact] void should_not_fault_the_session() => Fault.ShouldBeNull();
}
