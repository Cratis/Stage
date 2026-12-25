// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_intervals_that_do_not_overlap : a_booking_history
{
    SemanticExecutionPlan _plan = null!;

    void Establish() => _plan = Plan("DateTime", StartToEnd, "released by BookingCancelled");

    [Fact] void should_rebuild_a_single_booking() => Rebuild(_plan, Booked(First, At("10:00"), At("11:00"))).Facts.Length.ShouldEqual(1);

    [Theory]
    [InlineData("12:00", "13:00", "north")]
    [InlineData("11:00", "12:00", "north")]
    [InlineData("09:00", "10:00", "north")]
    [InlineData("10:00", "11:00", "south")]
    [InlineData("10:00", "11:00", "NORTH")]
    void should_rebuild_separate_touching_and_differently_scoped_bookings(string start, string end, string roomId) =>
        Rebuild(_plan, Booked(First, At("10:00"), At("11:00")), Booked(Second, At(start), At(end), roomId)).Facts.Length.ShouldEqual(2);

    [Fact]
    void should_rebuild_a_cancelled_interval_booked_again() =>
        Rebuild(_plan, Booked(First, At("10:00"), At("11:00")), Cancelled(First), Booked(Second, At("10:00"), At("11:00"))).Facts.Length.ShouldEqual(3);

    [Fact]
    void should_rebuild_a_moved_booking_and_the_interval_it_left() =>
        Rebuild(_plan, Booked(First, At("10:00"), At("11:00")), Booked(First, At("10:30"), At("11:30")), Booked(Second, At("10:00"), At("10:30"))).Facts.Length.ShouldEqual(3);
}
