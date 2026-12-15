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
        module Work
          feature Tasks
            slice StateView List
              readmodel TaskView
                name String key
                dueOn Date
              query Overdue => TaskView[]
                calendar from $context.timeZone
                filter dueOn < today
        """;

    static readonly Lazy<Assembly> _application = new(() =>
    {
        var plan = invoice_model.Plan(invoice_model.Compile(Source));
        Assert.True(plan.Success, string.Join("; ", plan.Diagnostics));
        var files = plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs")
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))).ToArray();
        return RenderedOutput.Load(files, clientOnly: true);
    });

    [Theory]
    [InlineData("Asia/Tokyo", 1)]
    [InlineData("America/Los_Angeles", 0)]
    [InlineData(null, 0)]
    public async Task should_use_the_context_date_or_reject_without_context(string? zone, int count)
    {
        var model = _application.Value.GetTypes().Single(type => type.Name == "TaskView");
        var proof = typeof(when_executing_a_query_with_a_calendar).GetMethod(nameof(Perform), BindingFlags.NonPublic | BindingFlags.Static)!;
        var query = (Task<IList>)proof.MakeGenericMethod(model).Invoke(null, [zone])!;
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

    static async Task<IList> Perform<T>(string? zone)
    {
        var readModels = Substitute.For<IReadModels>();
        var values = typeof(T).GetConstructors().Single().GetParameters()
            .Select(parameter => parameter.ParameterType == typeof(DateOnly) ? (object)new DateOnly(2026, 1, 1) : "invoice").ToArray();
        var row = (T)Activator.CreateInstance(typeof(T), values)!;
        readModels.GetInstances<T>(Arg.Any<EventCount?>()).Returns(Task.FromResult<IEnumerable<T>>([row]));
        var calendar = Substitute.For<IApplicationCalendar>();
        calendar.Read(Arg.Any<DateTimeOffset>(), Arg.Any<TenantId>(), Arg.Any<TimeZoneInfo?>(), Arg.Any<CancellationToken>())
            .Returns(call => new ClockReading(call.Arg<DateTimeOffset>(), call.Arg<TimeZoneInfo?>() ?? TimeZoneInfo.Utc));
        var time = Substitute.For<TimeProvider>();
        time.GetUtcNow().Returns(new DateTimeOffset(2026, 1, 2, 0, 30, 0, TimeSpan.Zero));
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Calendar:Context:timeZone"] = zone }).Build();
        var zones = Activator.CreateInstance(_application.Value.GetTypes().Single(type => type.Name == "CommandCalendarZones"), settings);
        var result = (Task<IEnumerable<T>>)typeof(T).GetMethod("Overdue")!.Invoke(null, [readModels, calendar, Substitute.For<ITenantIdAccessor>(), time, zones])!;
        return (await result).ToArray();
    }
}
#endif
