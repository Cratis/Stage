// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_stored_personal_data_changes;

public class and_a_graph_query_reads_the_field : a_runtime_with_personal_data
{
    string _rows = null!;

    async Task Because()
    {
        Store(0, "carol");
        _clock.Advance(Interval);
        _rows = Names((IEnumerable<object>)(await Perform("PersonById", new() { ["recordId"] = "first" }))!);
    }

    [Fact] void should_answer_with_the_stored_value() => _rows.ShouldEqual("carol");
}
