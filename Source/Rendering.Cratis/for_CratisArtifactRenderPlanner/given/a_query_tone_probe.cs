// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;

public static class a_query_tone_probe
{
    public const string Source = """
        using Cratis.Arc.Calendar;
        using Cratis.Arc.Tenancy;
        using Cratis.Chronicle.Events;
        using Cratis.Chronicle.ReadModels;
        using Invoices.Billing.Invoicing.Lookup;
        using NSubstitute;
        using Xunit;

        namespace Invoices.Probes;

        public class query_tones
        {
            [Fact]
            public async Task should_tone_rows_by_the_local_date_in_the_declared_zone()
            {
                var summaries = new[] { ("past", "2026-11-13"), ("today", "2026-11-14"), ("future", "2026-11-15") }
                    .Select(row => new InvoiceSummary(Number: row.Item1, DueDate: DateOnly.Parse(row.Item2), Status: row.Item1 == "future" ? "stuck" : "open")).ToArray();
                var readModels = Substitute.For<IReadModels>();
                readModels.GetInstances<InvoiceSummary>(Arg.Any<EventCount>()).Returns(Task.FromResult<IEnumerable<InvoiceSummary>>(summaries));

                var instant = new DateTimeOffset(2026, 11, 13, 23, 30, 0, TimeSpan.Zero); // 00:30 on the 14th in Oslo, still the 13th in UTC
                var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Oslo");
                var calendar = Substitute.For<IApplicationCalendar>();
                calendar.Read(Arg.Any<DateTimeOffset>(), Arg.Any<TenantId>(), Arg.Any<TimeZoneInfo?>(), Arg.Any<CancellationToken>())
                    .Returns(call => new ClockReading(call.Arg<DateTimeOffset>(), call.Arg<TimeZoneInfo?>() ?? zone));
                var tenants = Substitute.For<ITenantIdAccessor>();
                var time = Substitute.For<TimeProvider>();
                time.GetUtcNow().Returns(instant);

                var rows = (await InvoiceSummary.ListOpenInvoices(readModels, calendar, tenants, time)).ToDictionary(row => row.Number);

                Assert.Equal(("Overdue", "danger"), (rows["past"].DueState, rows["past"].DueStateTone));
                Assert.Equal(("Due today", "warning"), (rows["today"].DueState, rows["today"].DueStateTone));
                Assert.Equal(("Not due", "success"), (rows["future"].DueState, rows["future"].DueStateTone));

                var standing = (await InvoiceSummary.ListByStatus(readModels)).ToDictionary(row => row.Number);
                Assert.Equal(("Stuck", "danger"), (standing["future"].Standing, standing["future"].StandingTone));
                Assert.Null(standing["past"].Standing);
                Assert.Null(standing["past"].StandingTone);
            }
        }
        """;
}
