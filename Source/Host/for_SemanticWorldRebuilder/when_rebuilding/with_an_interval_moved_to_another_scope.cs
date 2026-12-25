// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_an_interval_moved_to_another_scope : a_booking_history
{
    SemanticExecutionPlan _plan = null!;

    void Establish() => _plan = Plan("DateTime", StartToEnd);

    [Fact]
    void should_rebuild_another_booking_of_the_period_in_the_earlier_scope() =>
        Rebuild(_plan, ThenBookedIn("north")).Facts.Length.ShouldEqual(3);

    [Fact]
    void should_refuse_another_booking_of_the_period_in_the_new_scope()
    {
        var error = Catch.Exception(() => Rebuild(_plan, ThenBookedIn("south")));
        error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
        error.Message.ShouldContain("violate constraint 'NoDoubleBooking'");
    }

    static AppendedEventResponse[] ThenBookedIn(string roomId) =>
    [
        Booked(First, At("10:00"), At("11:00")),
        Booked(First, At("10:00"), At("11:00"), "south"),
        Booked(Second, At("10:00"), At("11:00"), roomId)
    ];
}
