// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;

namespace Cratis.Stage.Host.for_SemanticInbox.given;

internal sealed class ChunkRpcClock : TimeProvider
{
    readonly ConcurrentDictionary<Deadline, byte> _deadlines = new();
    DateTimeOffset _now = DateTimeOffset.UnixEpoch;

    public override DateTimeOffset GetUtcNow() => _now;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var deadline = new Deadline(this, _now + dueTime, callback, state);
        _deadlines.TryAdd(deadline, 0);
        return deadline;
    }

    internal void Advance(TimeSpan elapsed)
    {
        _now += elapsed;
        foreach (var deadline in _deadlines.Keys)
        {
            if (deadline.Due <= _now && _deadlines.TryRemove(deadline, out _))
            {
                deadline.Fire();
            }
        }
    }

    sealed class Deadline(ChunkRpcClock clock, DateTimeOffset due, TimerCallback callback, object? state) : ITimer
    {
        internal DateTimeOffset Due => due;

        internal void Fire() => callback(state);

        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

        public void Dispose() => Remove();

        public ValueTask DisposeAsync()
        {
            Remove();
            return ValueTask.CompletedTask;
        }

        void Remove() => clock._deadlines.TryRemove(this, out _);
    }
}
