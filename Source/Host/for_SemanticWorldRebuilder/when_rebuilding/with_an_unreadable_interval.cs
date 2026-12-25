// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_an_unreadable_interval : a_booking_history
{
    const string FromLength = "no overlap startsAt for minutes minutes on RoomBooked per roomId";
    const string FromDays = "no overlap startsAt for minutes days on RoomBooked per roomId";
    const string Start = "2026-10-15T10:00:00.0000000+00:00";
    const string End = "2026-10-15T11:00:00.0000000+00:00";
    const string FirstInstant = "0001-01-01T00:00:00.0000000+00:00";
    const string LastInstant = "9999-12-31T23:59:59.9999999+00:00";

    [Theory]
    [InlineData(End, Start, 60, StartToEnd)]
    [InlineData(Start, Start, 60, StartToEnd)]
    [InlineData("2026-10-15T10:00:00.0000000", End, 60, StartToEnd)]
    [InlineData(Start, End, 0, FromLength)]
    [InlineData(Start, End, -60, FromLength)]
    [InlineData(Start, End, int.MaxValue, FromDays)]
    [InlineData(FirstInstant, End, 60, StartToEnd, "buffer before 1 minutes")]
    [InlineData(Start, LastInstant, 60, StartToEnd, "buffer after 1 minutes")]
    void should_refuse_by_the_name_of_the_constraint(string startsAt, string endsAt, int minutes, params string[] rules)
    {
        var error = Catch.Exception(() => Rebuild(Plan("DateTime", rules), Booked(First, startsAt, endsAt, minutes: minutes)));
        error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
        error.Message.ShouldContain("'NoDoubleBooking' cannot read a valid interval");
        error.Message.ShouldNotContain(startsAt);
    }
}
