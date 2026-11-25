// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Specifications.Commands.for_SemanticRuleEvaluation;

public class when_evaluating_fixed_calendars : Specification
{
    [Theory]
    [InlineData("2026-03-28T23:30:00Z", 1, "2026-03-30", "2026-03-30")]
    [InlineData("2026-03-28T22:30:00Z", 1, "2026-03-29", "2026-03-30")]
    [InlineData("2026-10-24T22:30:00Z", 1, "2026-10-26", "2026-10-25")]
    [InlineData("2026-10-25T23:30:00Z", -1, "2026-10-25", "2026-10-25")]
    public void should_distinguish_calendar_days_from_elapsed_days_across_dst(string instant, int days, string calendarDate, string elapsedDate)
    {
        var clock = Clock(instant, "Europe/Berlin");
        clock.Value(new(SemanticClockKind.Today, days, SemanticClockUnit.Day)).ShouldEqual(SemanticValue.Text(calendarDate));
        clock.Value(new(SemanticClockKind.Now, days, SemanticClockUnit.Day) { DateOf = true }).ShouldEqual(SemanticValue.Text(elapsedDate));
    }

    [Theory]
    [InlineData("UTC", "2026-03-28")]
    [InlineData("Europe/Berlin", "2026-03-29")]
    public void should_project_explicit_offset_instants_at_local_midnight(string zone, string date)
    {
        var clock = Clock("2026-03-28T23:00:00Z", zone);
        clock.Value(new(SemanticClockKind.Today, 0, SemanticClockUnit.Day)).ShouldEqual(SemanticValue.Text(date));
        clock.DateOf(SemanticValue.Text("2026-03-28T18:00:00-05:00")).ShouldEqual(SemanticValue.Text(date));
    }

    [Theory]
    [InlineData("Not/AZone")]
    [InlineData("W. Europe Standard Time")]
    [InlineData("")]
    public void should_never_replace_an_invalid_or_windows_zone_with_utc(string zone) =>
        Assert.Throws<InvalidSemanticContract>(() => Clock("2026-03-28T23:00:00Z", zone)).Message
            .ShouldEqual($"The calendar time zone '{zone}' is not a known IANA time zone.");

    [Fact]
    public void should_refuse_an_offsetless_projected_property() =>
        Assert.Throws<InvalidSemanticContract>(() => Clock("2026-03-28T23:00:00Z", "UTC").DateOf(SemanticValue.Text("2026-03-28T23:00:00"))).Message
            .ShouldEqual("'date of' requires a date-time with an explicit offset.");

    static SemanticCommandClock Clock(string instant, string zone) => new(DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture), zone);
}
