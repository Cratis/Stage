// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_declared_interval_lengths_and_buffers : a_booking_history
{
    const string FromLength = "no overlap startsAt for minutes minutes on RoomBooked per roomId";
    const string HalfHour = "no overlap startsAt for 30 minutes on RoomBooked per roomId";
    const string TwoHours = "no overlap startsAt for 2 hours on RoomBooked per roomId";
    const string Before = "buffer before 10 minutes";
    const string After = "buffer after 15 minutes";

    // The first booking runs from 10:00 to 11:00, and the declared length replaces the end of both.
    [Theory]
    [InlineData("11:00", "12:00", FromLength)]
    [InlineData("10:30", "11:30", HalfHour)]
    [InlineData("12:00", "13:00", TwoHours)]
    [InlineData("11:10", "12:00", StartToEnd, Before)]
    [InlineData("11:15", "12:00", StartToEnd, After)]
    [InlineData("11:15", "12:00", StartToEnd, Before, After)]
    [InlineData("09:00", "09:45", StartToEnd, Before, After)]
    void should_rebuild_a_kept_distance(string start, string end, params string[] rules) =>
        Rebuild(Plan("DateTime", rules), Booked(First, At("10:00"), At("11:00")), Booked(Second, At(start), At(end))).Facts.Length.ShouldEqual(2);

    [Theory]
    [InlineData("10:59", "11:00", FromLength)]
    [InlineData("10:29", "11:30", HalfHour)]
    [InlineData("11:59", "13:00", TwoHours)]
    [InlineData("11:09", "12:00", StartToEnd, Before)]
    [InlineData("11:14", "12:00", StartToEnd, After)]
    [InlineData("11:14", "12:00", StartToEnd, Before, After)]
    [InlineData("09:00", "09:46", StartToEnd, Before, After)]
    void should_refuse_a_distance_that_is_not_kept(string start, string end, params string[] rules)
    {
        var error = Catch.Exception(() => Rebuild(Plan("DateTime", rules), Booked(First, At("10:00"), At("11:00")), Booked(Second, At(start), At(end))));
        error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
        error.Message.ShouldContain("violate constraint 'NoDoubleBooking'");
    }
}
