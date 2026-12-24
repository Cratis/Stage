// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_stored_personal_data_changes;

public class and_the_number_of_events_differs : a_runtime_with_personal_data
{
    string _answer = null!;

    async Task Because()
    {
        _reader.Answer = Task.FromResult(_log.Facts.Skip(1).ToImmutableArray());
        _clock.Advance(Interval);
        _answer = await Summaries();
    }

    [Fact] void should_fault_the_session() => Fault.ShouldNotBeNull();
    [Fact] void should_not_answer_with_the_values_it_held() => _answer.ShouldEqual(string.Empty);
}
