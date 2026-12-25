// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_overlapping_intervals : a_booking_history
{
    SemanticExecutionPlan _plan = null!;

    void Establish() => _plan = Plan("DateTime", StartToEnd, "released by BookingCancelled", "ignore casing");

    [Theory]
    [InlineData("10:59", "12:00", "+00:00", "north")]
    [InlineData("10:15", "10:45", "+00:00", "north")]
    [InlineData("09:00", "12:00", "+00:00", "north")]
    [InlineData("12:30", "13:30", "+02:00", "north")]
    [InlineData("10:00", "11:00", "+00:00", "NORTH")]
    void should_refuse_a_second_booking_of_the_same_room(string start, string end, string offset, string roomId) =>
        ShouldRefuse(Booked(First, At("10:00"), At("11:00")), Booked(Second, At(start, offset), At(end, offset), roomId));

    [Fact]
    void should_refuse_a_booking_that_overlaps_a_moved_one() =>
        ShouldRefuse(Booked(First, At("10:00"), At("11:00")), Booked(First, At("12:00"), At("13:00")), Booked(Second, At("12:30"), At("13:30")));

    [Fact]
    void should_refuse_a_booking_when_only_another_booking_was_cancelled() =>
        ShouldRefuse(Booked(First, At("10:00"), At("11:00")), Cancelled(Second), Booked(Second, At("10:00"), At("11:00")));

    void ShouldRefuse(params AppendedEventResponse[] history)
    {
        var error = Catch.Exception(() => Rebuild(_plan, history));
        error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
        error.Message.ShouldContain("violate constraint 'NoDoubleBooking'");
        error.Message.ShouldNotContain("2026-10-15");
    }
}
