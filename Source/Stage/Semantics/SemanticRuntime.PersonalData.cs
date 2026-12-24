// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Semantics;

internal sealed partial class SemanticRuntime
{
    static readonly TimeSpan _comparisonInterval = TimeSpan.FromSeconds(30);

    // The read has no upper bound or page size, so it gets more time than an append or a suffix read.
    static readonly TimeSpan _comparisonReadTimeout = TimeSpan.FromMinutes(2);

    readonly SemanticPersonalData _personalData;
    long? _comparedAt;
    ITimer? _comparison;
    bool _disposed;

    internal ISemanticPersonalFactReader? PersonalFacts { get; init; }

    internal TimeProvider ComparisonTime { get; init; } = TimeProvider.System;

    bool ComparesPersonalData => PersonalFacts is not null && !_personalData.IsEmpty;

    // Commit only extends the world, so what a decision reads is compared before the decision is made.
    async Task<bool> CompareBeforeDeciding() => !ComparesPersonalData || _appender is not ISemanticFactTail tail || await Refresh(tail);

    // Returns false when the operation cannot continue, as Extend does. The caller holds the gate.
    async Task<bool> Compare()
    {
        if (!ComparesPersonalData || UntilComparison() > TimeSpan.Zero)
        {
            return true;
        }

        var held = _world.Facts.Where(_personalData.IsIn).ToArray();
        if (held.Length == 0)
        {
            return true;
        }

        // Taken before the read, so the interval counts from the moment the values were asked for.
        var started = ComparisonTime.GetTimestamp();
        using var reading = new CancellationTokenSource();
        try
        {
            // Compares held values with the event log.
            var stored = await PersonalFacts!.Read(_personalData.Events, _knownTail, reading.Token).WaitAsync(_comparisonReadTimeout, ComparisonTime);
            if (stored.Length != held.Length || held.Where((fact, index) => !SemanticPersonalData.AreSameEvent(fact, stored[index])).Any())
            {
                Fault("The events in the event log are not the events this session holds.");
                return false;
            }

            if (held.Where((fact, index) => !_personalData.Same(fact, stored[index])).Any() && !Take(stored))
            {
                return false;
            }

            _comparedAt = started;
            return true;
        }
        catch (Exception exception) when (exception is SemanticFactReadFailed or TimeoutException)
        {
            _readFailure = $"Cannot read the current facts: {exception.Message}";
            return false;
        }
        catch (Exception exception)
        {
            Fault($"Cannot read the current facts: {exception.Message}");
            return false;
        }
        finally
        {
            // A read that took too long must not go on in the kernel.
            await reading.CancelAsync();
        }
    }

    bool Take(ImmutableArray<SemanticFact> stored)
    {
        var next = 0;
        ImmutableArray<SemanticFact> facts = [.. _world.Facts.Select(fact => _personalData.IsIn(fact) ? _personalData.Take(fact, stored[next++]) : fact)];
        var established = _evaluator.EstablishWorld(SemanticProjectionAdmission.ForReplay(Plan), facts);
        if (established is not SemanticAccepted accepted)
        {
            Fault($"The current facts cannot establish the semantic world: {established}");
            return false;
        }

        _world = accepted.World;
        PublishChange();
        return true;
    }

    TimeSpan UntilComparison() => _comparedAt is { } comparedAt ? _comparisonInterval - ComparisonTime.GetElapsedTime(comparedAt) : TimeSpan.Zero;

    // Live queries are told of a change instead of asking, so the comparison must also run without a request.
    void CompareWhileSubscribed()
    {
        lock (_subscriptionsLock)
        {
            if (_comparison is null && !_disposed && ComparesPersonalData)
            {
                // The timer outlives the request that subscribes first, so it must not keep that request's context.
                using AsyncFlowControl? flow = ExecutionContext.IsFlowSuppressed() ? null : ExecutionContext.SuppressFlow();
                _comparison = ComparisonTime.CreateTimer(ComparisonDue, null, _comparisonInterval, Timeout.InfiniteTimeSpan);
            }
        }
    }

    void StopComparing()
    {
        lock (_subscriptionsLock)
        {
            _disposed = true;
            _comparison?.Dispose();
        }
    }

    void ComparisonDue(object? _)
    {
        lock (_subscriptionsLock)
        {
            if (_disposed)
            {
                return;
            }

            if (_subscriptions.Count == 0)
            {
                _comparison!.Change(_comparisonInterval, Timeout.InfiniteTimeSpan);
                return;
            }
        }

        DetachedWork.Run(CompareForSubscribers);
    }

    async Task CompareForSubscribers()
    {
        var next = _comparisonInterval;
        try
        {
            await _gate.WaitAsync();
            try
            {
                if (await TryBringUpToDate())
                {
                    // A request may have compared since the timer was set. Timers use millisecond precision; do not round down.
                    var remaining = UntilComparison();
                    next = remaining > TimeSpan.Zero ? TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)) : next;
                }
                else if (FaultReason is null)
                {
                    // Subscribers read again and are refused, rather than keep an answer that could not be compared. A fault already told them.
                    PublishChange();
                }
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (ObjectDisposedException)
        {
            // The session ended while the comparison waited or ran.
        }
        finally
        {
            lock (_subscriptionsLock)
            {
                if (!_disposed)
                {
                    _comparison!.Change(next, Timeout.InfiniteTimeSpan);
                }
            }
        }
    }
}
