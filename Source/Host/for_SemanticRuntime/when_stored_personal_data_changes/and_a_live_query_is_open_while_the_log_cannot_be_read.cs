// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Reactive.Linq;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Cratis.Stage.Host.for_SemanticLiveQuery.given;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_stored_personal_data_changes;

public class and_a_live_query_is_open_while_the_log_cannot_be_read : a_runtime_with_personal_data
{
    Exception? _ended;

    async Task Because()
    {
        var observer = new a_recording_observer();
        using var subscription = ((IObservable<IEnumerable<DynamicReadModel>>)(await Perform("AllSummaries"))!).Select(Names).Subscribe(observer);
        await observer.Next();
        RefuseReads();
        _clock.Advance(Interval);
        _ended = await observer.Ended();
    }

    [Fact] void should_end_the_stream_with_a_failure() => _ended.ShouldNotBeNull();
    [Fact] void should_not_fault_the_session() => Fault.ShouldBeNull();
}
