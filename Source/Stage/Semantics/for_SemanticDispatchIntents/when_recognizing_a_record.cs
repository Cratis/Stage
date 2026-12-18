// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticDispatchIntents;

public class when_recognizing_a_record : Specification
{
    [Theory]
    [InlineData("cratis.stage.ability-dispatch-intent-recorded", 1u, true)]
    [InlineData("cratis.stage.ability-dispatch-intent-recorded", 2u, true)]
    [InlineData("Cratis.Stage.Ability-Dispatch-Intent-Recorded", 1u, false)]
    [InlineData("cratis.stage.ability-dispatch-intent-recorded ", 1u, false)]
    [InlineData("cratis.stage.ability-dispatch-intent-recorded-v2", 1u, false)]
    [InlineData("stage.ability-dispatch-intent-recorded", 1u, false)]
    [InlineData("ProjectRegistered", 1u, false)]
    void should_match_only_the_exact_id(string id, uint generation, bool expected) =>
        SemanticDispatchIntents.IsDispatchIntent(new Cratis.Chronicle.Contracts.Sequences.EventType { Id = id, Generation = generation }).ShouldEqual(expected);
}
