// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Reactive.Linq;
using Cratis.Arc.Queries;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Cratis.Stage.Host.for_SemanticLiveQuery.given;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticLiveQuery;

public class when_a_clock_dependent_query_crosses_a_boundary
{
    static readonly DateTimeOffset _start = new(2026, 3, 28, 22, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("calendar \"Europe/Oslo\"", "UTC")]
    [InlineData("calendar from $context.timeZone", "Europe/Oslo")]
    public async Task should_emit_at_each_local_date_change_without_a_world_change(string calendar, string contextZone)
    {
        var clock = new BoundaryClock(_start);
        using var runtime = CreateRuntime(calendar, contextZone, clock);
        var stream = await Perform(runtime, "Overdue");
        var observer = new a_recording_observer();
        using var subscription = stream.Select(rows => string.Join(',', rows.Select(row => row.Id).Order(StringComparer.Ordinal))).Subscribe(observer);
        var initial = await observer.Next();

        // Oslo enters daylight saving time on March 29, so the two midnights are only 23 hours apart.
        clock.Advance(TimeSpan.FromMinutes(31));
        var first = await observer.Next();
        clock.Advance(TimeSpan.FromHours(23));
        var second = await observer.Next();

        $"{initial}|{first}|{second}".ShouldEqual("|first|first,second");
    }

    [Fact]
    public async Task should_not_schedule_a_timer_for_a_query_without_clock_operands()
    {
        var clock = new BoundaryClock(_start);
        using var runtime = CreateRuntime("calendar \"Europe/Oslo\"", "UTC", clock);
        var stream = await Perform(runtime, "AllTasks");
        using var subscription = stream.Subscribe(_ => { });

        clock.TimersCreated.ShouldEqual(0);
    }

    static SemanticRuntime CreateRuntime(string calendar, string contextZone, TimeProvider clock)
    {
        var source = $$"""
            time zone "UTC"
            module Work
              feature Tasks
                slice StateView List
                  readmodel TaskView
                    name String key
                    dueOn Date
                  query Overdue => observable TaskView[]
                    {{calendar}}
                    filter dueOn < today
                  query AllTasks => observable TaskView[]
            """;
        var plan = compiled_plan.From(source);
        var model = plan.Model.Application.Modules.Single().Features.Single().Slices.Single().ReadModels.Single();
        var name = model.Properties.Single(property => property.Name == "name").Id;
        var dueOn = model.Properties.Single(property => property.Name == "dueOn").Id;
        var first = SemanticValue.Text("first");
        var second = SemanticValue.Text("second");
        var world = SemanticWorld.Create([], [
            new(model.Id, first, [new(name, first), new(dueOn, SemanticValue.Text("2026-03-28"))]),
            new(model.Id, second, [new(name, second), new(dueOn, SemanticValue.Text("2026-03-29"))])]);
        return new(plan, Substitute.For<IAppendSemanticFacts>(), world) { Zones = new(contextZone, []), QueryTime = clock };
    }

    static async Task<IObservable<IEnumerable<DynamicReadModel>>> Perform(SemanticRuntime runtime, string query)
    {
        var http = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var provider = new SemanticRuntimeQueryPerformerProvider([runtime], [new DynamicTypeFactory()], [http]);
        var performer = provider.Performers.Single(performer => performer.Name == query);
        var context = new QueryContext(performer.FullyQualifiedName, CorrelationId.NotSet, Paging.NotPaged, Sorting.None, []);
        return (IObservable<IEnumerable<DynamicReadModel>>)(await performer.Perform(context))!;
    }

    sealed class BoundaryClock(DateTimeOffset start) : TimeProvider
    {
        readonly List<BoundaryTimer> _timers = [];
        DateTimeOffset _now = start;

        public int TimersCreated => _timers.Count;

        public override DateTimeOffset GetUtcNow() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new BoundaryTimer(this, callback, state);
            timer.Change(dueTime, period);
            _timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan elapsed)
        {
            _now += elapsed;
            foreach (var timer in _timers.ToArray()) timer.FireIfDue();
        }

        sealed class BoundaryTimer(BoundaryClock clock, TimerCallback callback, object? state) : ITimer
        {
            DateTimeOffset? _due;

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                _due = dueTime == Timeout.InfiniteTimeSpan ? null : clock.GetUtcNow() + dueTime;
                return true;
            }

            public void Dispose() => _due = null;

            public ValueTask DisposeAsync()
            {
                _due = null;
                return ValueTask.CompletedTask;
            }

            public void FireIfDue()
            {
                if (_due is not { } due || due > clock.GetUtcNow()) return;
                _due = null;
                callback(state);
            }
        }
    }
}
