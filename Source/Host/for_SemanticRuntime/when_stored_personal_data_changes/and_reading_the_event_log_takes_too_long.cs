// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_stored_personal_data_changes;

public class and_reading_the_event_log_takes_too_long : a_runtime_with_personal_data
{
    Exception _refused = null!;

    async Task Because()
    {
        _reader.Answer = new TaskCompletionSource<ImmutableArray<SemanticFact>>().Task;
        _clock.Advance(Interval);
        var answer = Catch.Exception(async () => await Summaries());
        await _clock.Armed();
        _clock.Advance(TimeSpan.FromMinutes(2));
        _refused = await answer;
    }

    [Fact] void should_refuse_the_query() => _refused.ShouldBeOfExactType<SemanticQueryUnsupported>();
    [Fact] void should_stop_the_read() => _reader.Reading.IsCancellationRequested.ShouldBeTrue();
    [Fact] void should_not_fault_the_session() => Fault.ShouldBeNull();
}
