// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_stored_personal_data_changes;

public class and_the_interval_has_not_passed : a_runtime_with_personal_data
{
    int _reads;

    async Task Because()
    {
        Store(0, string.Empty);
        _reads = _reader.Reads;
        _clock.Advance(Interval - TimeSpan.FromMilliseconds(1));
        await Summaries();
        _reads = _reader.Reads - _reads;
    }

    [Fact] void should_not_read_the_stored_values_again() => _reads.ShouldEqual(0);
}
