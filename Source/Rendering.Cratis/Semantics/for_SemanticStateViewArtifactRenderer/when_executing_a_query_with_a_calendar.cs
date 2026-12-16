// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections;
using System.Reflection;
using System.Text;
using Cratis.Arc.Calendar;
using Cratis.Arc.Tenancy;
using Cratis.Arc.Validation;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.ReadModels;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateViewArtifactRenderer;

public class when_executing_a_query_with_a_calendar
{
    const string Source = """
        time zone "America/Los_Angeles"
        context
          readerZone time zone

        module Work
          feature Tasks
            slice StateView List
              readmodel TaskView
                name String key
                dueOn Date
                lastActivityAt DateTime optional
              query Overdue => TaskView[]
                calendar from $context.timeZone
                filter dueOn < today
              query Stale => TaskView[]
                calendar from $context.timeZone
                filter dueOn < today
                filter lastActivityAt <= now - 1 day
              query ApplicationOverdue => TaskView[]
                filter dueOn < today
        """;

    static readonly DateTimeOffset _boundary = new(2026, 1, 2, 0, 30, 0, TimeSpan.Zero);
    static readonly Lazy<Assembly> _application = new(() =>
    {
        var plan = invoice_model.Plan(invoice_model.Compile(Source));
        Assert.True(plan.Success, string.Join("; ", plan.Diagnostics));
        var files = plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs")
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))).ToArray();
        return RenderedOutput.Load(files, clientOnly: true);
    });

    [Theory]
    [InlineData("Asia/Tokyo", 2)]
    [InlineData("America/Los_Angeles", 0)]
    [InlineData(null, 0)]
    public async Task should_use_the_context_date_or_reject_without_context(string? zone, int count)
    {
        var query = Run("Overdue", zone, _boundary);
        if (zone is null)
        {
            var failure = await Record.ExceptionAsync(async () => await query);
            Assert.IsType<IValidationFailure>(failure, exactMatch: false);
        }
        else
        {
            Assert.Equal(count, (await query).Count);
        }
    }

    [Theory]
    [InlineData("Asia/Tokyo", -1, 0)]
    [InlineData("Asia/Tokyo", 0, 1)]
    [InlineData("America/Los_Angeles", 0, 0)]
    public async Task should_filter_by_the_same_readings_instant_and_local_date(string zone, int ticksFromBoundary, int count) =>
        Assert.Equal(count, (await Run("Stale", zone, _boundary.AddTicks(ticksFromBoundary))).Count);

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 2)]
    public async Task should_use_the_application_date_when_the_query_has_no_calendar(int ticksFromMidnight, int count)
    {
        var losAngelesMidnight = new DateTimeOffset(2026, 1, 2, 8, 0, 0, TimeSpan.Zero);
        Assert.Equal(count, (await Run("ApplicationOverdue", "Asia/Tokyo", losAngelesMidnight.AddTicks(ticksFromMidnight))).Count);
    }

    static Task<IList> Run(string method, string? zone, DateTimeOffset instant)
    {
        var model = _application.Value.GetTypes().Single(type => type.Name == "TaskView");
        var proof = typeof(when_executing_a_query_with_a_calendar).GetMethod(nameof(Perform), BindingFlags.NonPublic | BindingFlags.Static)!;
        return (Task<IList>)proof.MakeGenericMethod(model).Invoke(null, [method, zone, instant])!;
    }

    static T Row<T>(string name, DateTimeOffset? lastActivity)
    {
        var values = typeof(T).GetConstructors().Single().GetParameters()
            .Select<ParameterInfo, object?>(parameter => parameter.Name switch
            {
                "DueOn" => new DateOnly(2026, 1, 1),
                "LastActivityAt" => lastActivity,
                _ => name
            }).ToArray();
        return (T)Activator.CreateInstance(typeof(T), values)!;
    }

    static async Task<IList> Perform<T>(string method, string? zone, DateTimeOffset instant)
    {
        var readModels = Substitute.For<IReadModels>();
        var activity = _boundary.AddDays(-1).ToOffset(TimeSpan.FromHours(5.5));
        readModels.GetInstances<T>(Arg.Any<EventCount?>()).Returns(Task.FromResult<IEnumerable<T>>([Row<T>("dated", activity), Row<T>("undated", null)]));
        var calendar = Substitute.For<IApplicationCalendar>();
        calendar.Read(Arg.Any<DateTimeOffset>(), Arg.Any<TenantId>(), Arg.Any<TimeZoneInfo?>(), Arg.Any<CancellationToken>())
            .Returns(call => new ClockReading(call.Arg<DateTimeOffset>(), call.Arg<TimeZoneInfo?>() ?? TimeZoneInfo.Utc));
        var time = Substitute.For<TimeProvider>();
        time.GetUtcNow().Returns(instant);
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Calendar:Context:timeZone"] = zone, ["Calendar:Context:readerZone"] = zone }).Build();
        var zones = Activator.CreateInstance(_application.Value.GetTypes().Single(type => type.Name == "CommandCalendarZones"), settings);
        var tenants = Substitute.For<ITenantIdAccessor>();
        object?[] arguments = method == "ApplicationOverdue" ? [readModels, calendar, tenants, time] : [readModels, calendar, tenants, time, zones];
        var result = (Task<IEnumerable<T>>)typeof(T).GetMethod(method)!.Invoke(null, arguments)!;
        return (await result).ToArray();
    }
}
#endif
