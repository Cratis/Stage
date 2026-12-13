// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip;

public class when_comparing_scenarios : Specification
{
    [Theory]
    [InlineData("Override", "override", true)]
    [InlineData("UUIDInput", "UuidInput", false)]
    [InlineData("OrderId", "OrderKey", false)]
    void should_compare_scenario_names_by_their_stage_identifier(string authored, string recovered, bool equivalent)
    {
        var expected = given.comparison_profile_models.Scenario(authored);
        var actual = given.comparison_profile_models.Scenario(recovered);

        given.round_trip_model_comparison.Compare(expected, actual).IsEquivalent.ShouldEqual(equivalent);
    }

    [Theory]
    [InlineData("one", null, false, true)]
    [InlineData(null, "one", false, true)]
    [InlineData("one", "one", true, true)]
    [InlineData("other", null, false, false)]
    [InlineData(null, "other", false, false)]
    [InlineData(null, "other", true, false)]
    void should_only_ignore_sources_that_match_the_ordered_append_destination(string? commandSource, string? eventSource, bool indexed, bool equivalent)
    {
        var expected = given.comparison_profile_models.Scenario(commandSource: commandSource, eventSource: eventSource, indexed: indexed);
        var actual = given.comparison_profile_models.Scenario(indexed: indexed);

        given.round_trip_model_comparison.Compare(expected, actual).IsEquivalent.ShouldEqual(equivalent);
    }
}
