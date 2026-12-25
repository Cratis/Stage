// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_stored_personal_data_changes;

public class and_the_session_ends_during_the_comparison : a_runtime_with_personal_data
{
    readonly TaskCompletionSource<ImmutableArray<SemanticFact>> _read = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    int _reads;

    async Task Because()
    {
        _runtime.Subscribe(() => { });
        _reader.Answer = _read.Task;
        _clock.Advance(Interval);
        await _reader.Asked;
        _reads = _reader.Reads;
        _reader.Reading.Register(_finished.SetResult);
        _runtime.Dispose();
        _read.SetResult([.. _log.Facts]);
        await _finished.Task.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System);
        _clock.Advance(Interval);
    }

    [Fact] void should_not_read_again() => _reader.Reads.ShouldEqual(_reads);
    [Fact] void should_not_fault_the_session() => Fault.ShouldBeNull();
}
