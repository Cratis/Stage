// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using ProtoBuf.Grpc;

namespace Cratis.Stage.Semantics;

internal sealed class SemanticAppendDeadline(TimeProvider clock)
{
    static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);

    internal static SemanticAppendDeadline SystemClock { get; } = new(TimeProvider.System);

    internal TimeProvider Clock => clock;

    internal TimeSpan Remaining(long started) => _timeout - clock.GetElapsedTime(started);

    internal Task WaitFor(Task operation) => operation.WaitAsync(_timeout, clock);

    internal Task<TResult> WaitFor<TResult>(Task<TResult> operation) => operation.WaitAsync(_timeout, clock);

    internal Task<TResult> WaitFor<TResult>(Task<TResult> operation, long started)
    {
        var remaining = Remaining(started);
        return operation.WaitAsync(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, clock);
    }

    internal async Task<TResult> Call<TResult>(Func<CallContext, Task<TResult>> rpc)
    {
        using var deadline = new CancellationTokenSource(_timeout, clock);
        var response = await rpc(deadline.Token).WaitAsync(deadline.Token);

        // A staging RPC may complete even as its deadline fires. Do not advance to the log append in that case.
        deadline.Token.ThrowIfCancellationRequested();
        return response;
    }
}
