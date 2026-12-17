// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;


public class with_a_near_miss_intent_type : given.a_history_with_dispatch_intents
{
    [Theory]
    [InlineData("Cratis.Stage.Ability-Dispatch-Intent-Recorded")]
    [InlineData("cratis.stage.ability-dispatch-intent-recorded ")]
    [InlineData("cratis.stage.ability-dispatch-intent-recorded-2")]
    void should_still_refuse_the_unknown_type(string id) =>
        Catch.Exception(() => SemanticWorldRebuilder.Create(_plan, [_event, Intent(1, id)], 1)).ShouldBeOfExactType<SemanticWorldRebuildRefused>();
}
