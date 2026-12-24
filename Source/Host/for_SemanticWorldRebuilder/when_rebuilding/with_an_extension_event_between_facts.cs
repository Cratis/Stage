// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_an_extension_event_between_facts : given.a_history_with_dispatch_intents
{
    string[] _with = null!;
    string[] _without = null!;
    Exception? _refusal;

    void Because()
    {
        _with = Shape(SemanticWorldRebuilder.Create(_plan, [_event, Intent(1, "GiverGaveNoteOnScreen", content: "{not json"), Second(2)], 2));
        _without = Shape(SemanticWorldRebuilder.Create(_plan, [_event, Second(1)], 1));
        _refusal = Catch.Exception(() => SemanticWorldRebuilder.Create(_plan, [_event, Intent(1, "GiverGaveNoteOnScreen2")], 1));
    }

    [Fact] void should_rebuild_the_world_a_log_without_the_event_does() => _with.ShouldEqual(_without);
    [Fact] void should_keep_both_facts() => _with.Length.ShouldEqual(2);
    [Fact] void should_still_refuse_another_unknown_type() => _refusal.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
}
