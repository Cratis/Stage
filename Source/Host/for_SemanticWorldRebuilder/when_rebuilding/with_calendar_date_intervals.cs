// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_calendar_date_intervals : a_booking_history
{
    SemanticExecutionPlan _plan = null!;

    void Establish() => _plan = Plan("Date", StartToEnd, "buffer after 1 day");

    [Fact]
    void should_rebuild_when_the_day_between_is_kept() =>
        Rebuild(_plan, Booked(First, "2026-10-29", "2026-10-31"), Booked(Second, "2026-11-01", "2026-11-02")).Facts.Length.ShouldEqual(2);

    [Fact]
    void should_refuse_when_the_day_between_is_not_kept()
    {
        var error = Catch.Exception(() => Rebuild(_plan, Booked(First, "2026-10-29", "2026-10-31"), Booked(Second, "2026-10-31", "2026-11-02")));
        error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
        error.Message.ShouldContain("violate constraint 'NoDoubleBooking'");
    }
}
