// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Reactive.Disposables;
using System.Reactive.Subjects;
using System.Text.Json;
using Cratis.Arc.Calendar;

namespace Cratis.Stage.Semantics;

/// <summary>
/// The result of an <c language="csharp">observable</c> query: the current answer, then a new answer whenever a
/// change to the committed world or a calendar boundary changes it.
/// </summary>
/// <remarks>
/// <para>
/// Arc recognizes an observable query by the <see cref="ISubject{T}"/> a performer returns and streams every value
/// the subject emits. The world has no per-query change feed, so a change of the world re-reads the query and emits
/// only when the answer differs from the one last emitted: a command that touches another read model leaves this
/// query silent.
/// </para>
/// <para>
/// The subject listens to the world and, for clock-dependent queries, the calendar only while something observes it.
/// </para>
/// </remarks>
/// <typeparam name="T">The type the query answers with.</typeparam>
/// <param name="changes">The changes of the world the query reads.</param>
/// <param name="read">Reads the current answer.</param>
/// <param name="initial">The answer at the time the query was performed.</param>
/// <param name="calendar">The clock and zone for a clock-dependent query, if any.</param>
internal sealed class SemanticLiveQuery<T>(
    ISemanticWorldChanges changes,
    Func<Task<T>> read,
    T initial,
    (TimeProvider Clock, TimeZoneInfo Zone)? calendar = null) : ISubject<T>
{
    readonly Lock _lock = new();
    readonly List<IObserver<T>> _observers = [];
    IDisposable? _listening;
    ITimer? _boundary;
    T _current = initial;
    string _currentText = Text(initial);
    bool _refreshing;
    bool _stale;
    bool _ended;
    Exception? _failure;

    /// <summary>
    /// Gets the answer last emitted. Arc reads it to answer a plain request, which does not wait for the stream.
    /// </summary>
    public T Value
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    /// <inheritdoc/>
    public IDisposable Subscribe(IObserver<T> observer)
    {
        bool listen;
        lock (_lock)
        {
            if (_ended)
            {
                End(observer);
                return NoSubscription.Instance;
            }

            _observers.Add(observer);
            observer.OnNext(_current);
            listen = _listening is null && !_ended;
            if (listen)
            {
                Listen();
            }
        }

        if (listen)
        {
            // The world or date may have changed between answering the query and the first observer arriving.
            Changed();
        }

        return new Observation(this, observer);
    }

    /// <inheritdoc/>
    public void OnNext(T value)
    {
    }

    /// <inheritdoc/>
    public void OnError(Exception error) => Fail(error);

    /// <inheritdoc/>
    public void OnCompleted() => Fail(null);

    static string Text(T value) => JsonSerializer.Serialize(value);

    static void Emit(IObserver<T> observer, Exception? failure)
    {
        if (failure is null)
        {
            observer.OnCompleted();
        }
        else
        {
            observer.OnError(failure);
        }
    }

    static TimeSpan UntilNextDate(TimeProvider clock, TimeZoneInfo zone)
    {
        var now = clock.GetUtcNow();
        var remaining = LocalDateChanges.NextLocalDateChange(zone, now) - now;

        // Timers use millisecond precision; do not round down and refresh before the date changes.
        return TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds));
    }

    void End(IObserver<T> observer) => Emit(observer, _failure);

    void Listen()
    {
        var world = changes.Subscribe(Changed);
        if (calendar is not { } boundary)
        {
            _listening = world;
            return;
        }

        var (clock, zone) = boundary;
        var listening = new CompositeDisposable(world);
        _boundary = clock.CreateTimer(BoundaryReached, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        listening.Add(_boundary);
        _listening = listening;
        _boundary.Change(UntilNextDate(clock, zone), Timeout.InfiniteTimeSpan);

        void BoundaryReached(object? _)
        {
            lock (_lock)
            {
                // A queued callback may outlive the subscription it belonged to.
                if (ReferenceEquals(_listening, listening))
                {
                    Changed();
                    _boundary?.Change(UntilNextDate(clock, zone), Timeout.InfiniteTimeSpan);
                }
            }
        }
    }

    void Changed()
    {
        lock (_lock)
        {
            if (_ended)
            {
                return;
            }

            if (_refreshing)
            {
                _stale = true;
                return;
            }

            _refreshing = true;
        }

        // The change may be raised by, and the subscription may belong to, a request that ends before the read does.
        DetachedWork.Run(Refresh);
    }

    async Task Refresh()
    {
        while (true)
        {
            T value;
            try
            {
                value = await read();
            }
            catch (Exception error)
            {
                Fail(error);
                return;
            }

            lock (_lock)
            {
                if (_ended)
                {
                    return;
                }

                var text = Text(value);
                if (!string.Equals(text, _currentText, StringComparison.Ordinal))
                {
                    _current = value;
                    _currentText = text;
                    foreach (var observer in _observers.ToArray())
                    {
                        observer.OnNext(value);
                    }
                }

                if (!_stale)
                {
                    _refreshing = false;
                    return;
                }

                _stale = false;
            }
        }
    }

    void Fail(Exception? failure)
    {
        IObserver<T>[] observers;
        IDisposable? listening;
        lock (_lock)
        {
            if (_ended)
            {
                return;
            }

            _ended = true;
            _failure = failure;
            observers = [.. _observers];
            _observers.Clear();
            listening = _listening;
            _listening = null;
        }

        listening?.Dispose();
        foreach (var observer in observers)
        {
            Emit(observer, failure);
        }
    }

    void Unsubscribe(IObserver<T> observer)
    {
        IDisposable? listening = null;
        lock (_lock)
        {
            _observers.Remove(observer);
            if (_observers.Count == 0)
            {
                listening = _listening;
                _listening = null;
            }
        }

        listening?.Dispose();
    }

    sealed class Observation(SemanticLiveQuery<T> query, IObserver<T> observer) : IDisposable
    {
        public void Dispose() => query.Unsubscribe(observer);
    }

    sealed class NoSubscription : IDisposable
    {
        internal static readonly NoSubscription Instance = new();

        public void Dispose()
        {
        }
    }
}
