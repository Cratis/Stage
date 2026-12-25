// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_an_interval_claimed_again_after_a_release : a_booking_history
{
    SemanticExecutionPlan _plan = null!;

    void Establish() => _plan = Plan("DateTime", StartToEnd, "released by BookingCancelled");

    [Fact]
    void should_refuse_a_period_taken_since_the_release() =>
        ShouldRefuse(BookedAgain("10:30", "11:30"));

    [Fact]
    void should_rebuild_a_period_that_is_still_free() =>
        Rebuild(_plan, BookedAgain("11:00", "12:00")).Facts.Length.ShouldEqual(4);

    [Fact]
    void should_refuse_another_booking_of_the_period_claimed_again() =>
        ShouldRefuse([.. BookedAgain("11:00", "12:00"), Booked(Third, At("11:30"), At("12:30"))]);

    // The second booking takes the period that the first one left by its cancellation.
    static AppendedEventResponse[] BookedAgain(string start, string end) =>
        [Booked(First, At("10:00"), At("11:00")), Cancelled(First), Booked(Second, At("10:00"), At("11:00")), Booked(First, At(start), At(end))];

    void ShouldRefuse(params AppendedEventResponse[] history)
    {
        var error = Catch.Exception(() => Rebuild(_plan, history));
        error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
        error.Message.ShouldContain("violate constraint 'NoDoubleBooking'");
    }
}
