// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Linq.Expressions;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Reactive.Threading.Tasks;
using System.Reflection;
using System.Text;
using System.Xml.Linq;
using Cratis.Arc;
using Cratis.Arc.Calendar;
using Cratis.Arc.Tenancy;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateViewArtifactRenderer;

public class when_a_live_query_reaches_its_calendar_boundary
{
    internal const string Source = """
        context
          readerZone time zone

        module Work
          feature Tasks
            slice StateView List
              event Scheduled
                dueOn Date
                activity DateTime
              readmodel TaskView
                name String key
                dueOn Date
                activity DateTime optional
              projection Build => TaskView
                from Scheduled
                  name = $eventSourceId
                  dueOn = dueOn
                  activity = activity
              query Overdue => observable TaskView[]
                calendar from $context.readerZone
                filter dueOn < today
              query Stale => observable TaskView[]
                calendar from $context.readerZone
                filter activity <= now - 1 day
              query Classify => observable TaskView[]
                calendar "Europe/Oslo"
                tone dueState
                  danger "Overdue" when dueOn < today
                  otherwise success "Not due"
              specification AcrossMidnight
                given clock "2026-01-01T23:00:00Z"
                given time zone "Europe/Oslo"
                given Scheduled
                  for "scheduled"
                  dueOn = "2026-01-01"
                  activity = "2026-01-01T00:00:00Z"
                when query Overdue
                then result
                  name = "scheduled"
                  dueOn = "2026-01-01"
              specification BeforeMidnight
                given clock "2026-01-01T22:00:00Z"
                given time zone "Europe/Oslo"
                given Scheduled
                  for "scheduled"
                  dueOn = "2026-01-01"
                  activity = "2026-01-01T00:00:00Z"
                when query Overdue
                then no result
              specification FromSeededRow
                given clock "2026-01-01T23:00:00Z"
                given time zone "Europe/Oslo"
                given readmodel TaskView
                  name = "seeded"
                  dueOn = "2026-01-01"
                  activity = null
                when query Overdue
                then result
                  name = "seeded"
              specification LiteralCalendarWins
                given clock "2026-01-01T23:00:00Z"
                given time zone "UTC"
                given readmodel TaskView
                  name = "seeded"
                  dueOn = "2026-01-01"
                  activity = null
                when query Classify
                then result
                  name = "seeded"
                  dueState = "Overdue"
                  dueStateTone = "danger"
        """;

    static readonly DateTimeOffset _start = new(2026, 1, 1, 22, 0, 0, TimeSpan.Zero);
    static readonly Lazy<Assembly> _application = new(() =>
    {
        var plan = invoice_model.Plan(invoice_model.Compile(Source));
        Assert.True(plan.Success, string.Join("; ", plan.Diagnostics));
        var files = plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs")
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))).ToArray();
        return RenderedOutput.Load(files, clientOnly: true);
    });

    [Theory]
    [InlineData("Overdue", 60)]
    [InlineData("Stale", 30)]
    public async Task should_include_a_row_at_its_boundary_without_a_chronicle_change(string query, int minutesUntilBoundary)
    {
        var model = _application.Value.GetTypes().Single(type => type.Name == "TaskView");
        var perform = typeof(when_a_live_query_reaches_its_calendar_boundary).GetMethod(nameof(Perform), BindingFlags.Static | BindingFlags.NonPublic)!;
        await (Task)perform.MakeGenericMethod(model).Invoke(null, [query, TimeSpan.FromMinutes(minutesUntilBoundary)])!;
    }

    static async Task Perform<T>(string query, TimeSpan untilBoundary)
    {
        var values = typeof(T).GetConstructors().Single().GetParameters()
            .Select<ParameterInfo, object?>(parameter => parameter.Name switch
            {
                "DueOn" => new DateOnly(2026, 1, 1),
                "Activity" => _start.AddDays(-1).AddMinutes(30),
                _ => "scheduled"
            }).ToArray();
        var row = (T)Activator.CreateInstance(typeof(T), values)!;
        using var candidates = new BehaviorSubject<IEnumerable<T>>([row]);
        var readModels = Substitute.For<ObservableReadModels>();
        readModels.Observe<T>(Arg.Any<Expression<Func<T, bool>>?>()).Returns(candidates);
        var clock = new FakeTimeProvider(_start);
        var calendar = Substitute.For<IApplicationCalendar>();
        calendar.ResolveZone(Arg.Any<TenantId>(), Arg.Any<TimeZoneInfo?>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<TimeZoneInfo>());
        var boundaries = new ClockBoundaries(calendar, clock, Substitute.For<ITenantScope>(), Options.Create(new ArcOptions()));
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Calendar:Context:readerZone"] = "Europe/Oslo" }).Build();
        var zones = Activator.CreateInstance(_application.Value.GetTypes().Single(type => type.Name == "CommandCalendarZones"), settings);
        var result = (IObservable<IEnumerable<T>>)typeof(T).GetMethod(query)!.Invoke(null, [readModels, boundaries, Substitute.For<ITenantIdAccessor>(), zones])!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var first = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var emissions = result.Select(rows => rows.Count()).Do(count => first.TrySetResult(count)).Take(2).ToArray().ToTask(timeout.Token);
        Assert.Equal(0, await first.Task.WaitAsync(timeout.Token));

        clock.Advance(untilBoundary - TimeSpan.FromTicks(1));
        Assert.False(emissions.IsCompleted);
        clock.Advance(TimeSpan.FromTicks(1));

        var observed = await emissions;
        Assert.Equal([0, 1], observed);
    }
}

public class when_a_live_query_reaches_its_calendar_boundary_in_generated_specifications : a_generated_application
{
    protected override ArtifactRenderPlan CreatePlan() => invoice_model.Plan(invoice_model.Compile(when_a_live_query_reaches_its_calendar_boundary.Source));

    [Fact]
    public async Task should_observe_the_expected_rows_with_projected_history_or_pins()
    {
        // Run the emitted project so Chronicle discovers its actual event and projection types.
        await Run("live-calendar-build.log", "build", "InvoiceApp.csproj", "-c", "Debug", "-warnaserror", "--nologo");
        await Run("live-calendar-test.log", "test", "InvoiceApp.csproj", "-c", "Debug", "--no-build", "--no-restore", "--nologo", "--logger", "trx;LogFileName=live-calendar.trx", "--results-directory", _evidence.FullName);
        var outcomes = GeneratedTestResults.Read(XDocument.Load(Path.Combine(_evidence.FullName, "live-calendar.trx")));
        Assert.Contains(outcomes, result => result.Matches(className: "when_across_midnight_is_queried"));
        Assert.Contains(outcomes, result => result.Matches(className: "when_before_midnight_is_queried"));
        Assert.Contains(outcomes, result => result.Matches(className: "when_from_seeded_row_is_queried"));
        Assert.Contains(outcomes, result => result.Matches(className: "when_literal_calendar_wins_is_queried", methodName: "should_return_result_1_with_due_state"));
        Assert.Contains(outcomes, result => result.Matches(className: "when_literal_calendar_wins_is_queried", methodName: "should_return_result_1_with_due_state_tone"));
    }
}
#endif
