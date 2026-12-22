// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage;

/// <summary>
/// Runs background work that outlives the request that caused it.
/// </summary>
/// <remarks>
/// <see cref="Task.Run(Func{Task})"/> carries the ambient context of its caller, including the current HTTP context.
/// Work that continues after the request ended would then resolve services, caller and tenant from a disposed request.
/// </remarks>
internal static class DetachedWork
{
    /// <summary>
    /// Queues work without the ambient context of the caller.
    /// </summary>
    /// <param name="work">The work to run. It must handle its own failures.</param>
    internal static void Run(Func<Task> work) => ThreadPool.UnsafeQueueUserWorkItem(static state => _ = state(), work, preferLocal: false);
}
