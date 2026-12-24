// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Reactive.Linq;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Cratis.Stage.Host.for_SemanticLiveQuery.given;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_stored_personal_data_changes;

public class and_a_live_query_is_open : a_runtime_with_personal_data
{
    string _initial = null!;
    string _first = null!;
    string _second = null!;

    async Task Because()
    {
        var observer = new a_recording_observer();
        using var subscription = ((IObservable<IEnumerable<DynamicReadModel>>)(await Perform("AllSummaries"))!).Select(Names).Subscribe(observer);
        _initial = await observer.Next();
        Store(0, string.Empty);
        _clock.Advance(Interval);
        _first = await observer.Next();
        await _clock.Armed();
        Store(1, string.Empty);
        _clock.Advance(Interval);
        _second = await observer.Next();
    }

    [Fact] void should_start_with_the_values_it_was_opened_with() => _initial.ShouldEqual("alice,bob");
    [Fact] void should_emit_the_stored_values_without_a_request() => _first.ShouldEqual(",bob");
    [Fact] void should_keep_comparing() => _second.ShouldEqual(",");
}
