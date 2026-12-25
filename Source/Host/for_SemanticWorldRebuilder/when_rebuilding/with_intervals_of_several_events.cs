// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_intervals_of_several_events : a_booking_history
{
    SemanticExecutionPlan _plan = null!;

    void Establish() => _plan = Plan("DateTime", StartToEnd, "no overlap heldFrom for minutes minutes on RoomHeld per room");

    [Fact]
    void should_refuse_a_booking_that_overlaps_a_hold() =>
        ShouldRefuse(Held(First, At("10:00"), 60), Booked(Second, At("10:59"), At("12:00")));

    [Fact]
    void should_refuse_a_hold_that_overlaps_a_booking() =>
        ShouldRefuse(Booked(First, At("10:00"), At("11:00")), Held(Second, At("09:01"), 60));

    [Fact]
    void should_rebuild_a_booking_that_touches_a_hold() =>
        Rebuild(_plan, Held(First, At("10:00"), 60), Booked(Second, At("11:00"), At("12:00"))).Facts.Length.ShouldEqual(2);

    [Fact]
    void should_rebuild_a_hold_replaced_by_the_booking_of_its_source() =>
        Rebuild(_plan, Held(First, At("10:00"), 60), Booked(First, At("10:30"), At("11:30")), Held(Second, At("10:00"), 30)).Facts.Length.ShouldEqual(3);

    void ShouldRefuse(params AppendedEventResponse[] history)
    {
        var error = Catch.Exception(() => Rebuild(_plan, history));
        error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
        error.Message.ShouldContain("violate constraint 'NoDoubleBooking'");
    }
}
