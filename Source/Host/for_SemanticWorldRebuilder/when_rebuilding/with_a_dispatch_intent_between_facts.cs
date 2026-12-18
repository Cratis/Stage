// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;


public class with_a_dispatch_intent_between_facts : given.a_history_with_dispatch_intents
{
    string[] _withIntent = null!;
    string[] _without = null!;

    void Because()
    {
        _withIntent = Shape(SemanticWorldRebuilder.Create(_plan, [_event, Intent(1), Second(2)], 2));
        _without = Shape(SemanticWorldRebuilder.Create(_plan, [_event, Second(1)], 1));
    }

    [Fact] void should_rebuild_the_world_a_log_without_the_intent_does() => Assert.Equal(_without, _withIntent);
    [Fact] void should_keep_both_facts() => Assert.Equal(2, _withIntent.Length);
}
