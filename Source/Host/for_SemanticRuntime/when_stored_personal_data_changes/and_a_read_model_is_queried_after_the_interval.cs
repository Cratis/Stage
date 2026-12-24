// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_stored_personal_data_changes;

public class and_a_read_model_is_queried_after_the_interval : a_runtime_with_personal_data
{
    string _answer = null!;
    string _next = null!;
    int _factsBefore;
    int _factsAfter;
    int _reads;

    async Task Because()
    {
        Store(0, string.Empty);
        _factsBefore = (await _runtime.Facts()).Length;
        _reads = _reader.Reads;
        _clock.Advance(Interval);
        _answer = await Summaries();
        _next = await Summaries();
        _reads = _reader.Reads - _reads;
        _factsAfter = (await _runtime.Facts()).Length;
    }

    [Fact] void should_answer_with_the_stored_values() => _answer.ShouldEqual("first::one,second:bob:two");
    [Fact] void should_keep_answering_with_them() => _next.ShouldEqual(_answer);
    [Fact] void should_read_them_once() => _reads.ShouldEqual(1);
    [Fact] void should_keep_the_number_of_facts() => _factsAfter.ShouldEqual(_factsBefore);
    [Fact] void should_not_fault_the_session() => Fault.ShouldBeNull();
}
