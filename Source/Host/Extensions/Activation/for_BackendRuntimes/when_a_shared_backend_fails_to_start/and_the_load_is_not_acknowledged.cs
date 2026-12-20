// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Activation.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Activation.for_BackendRuntimes.when_a_shared_backend_fails_to_start;

public class and_the_load_is_not_acknowledged : a_process_tier
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    async Task should_retire_the_host_when_a_pending_load_times_out_or_is_cancelled(bool cancel)
    {
        var host = Script(
            "host",
            $"""
            while read cmd system port folder; do
              case "$cmd:$system" in
                load:Pending) : > "{Path.Combine(_scripts, "pending")}" ;;
                load:*) echo "loaded $system" ;;
                unload:*) echo "unloaded $system" ;;
              esac
            done
            """);
        _options.Execution.Hosts["dotnet"] = new() { Command = host };
        var package = await LoadBackend();
        using var runtime = new SharedHostBackendRuntime(Options, Logger<SharedHostBackendRuntime>());
        await using var healthy = await runtime.Start(Launch("Mail", package, ExecutionTier.SharedHost, Listen()), CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new FileSystemWatcher(_scripts, "pending");
        watcher.Created += (_, _) => pending.TrySetResult();
        watcher.EnableRaisingEvents = true;
        if (!cancel) _options.Execution.StartTimeout = TimeSpan.FromSeconds(1);

        var start = runtime.Start(Launch("Pending", package, ExecutionTier.SharedHost, Listen()), cancellation.Token);
        if (cancel)
        {
            await pending.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start);
        }
        else
        {
            await Assert.ThrowsAsync<BackendStartException>(() => start);
        }

        await healthy.Exited.WaitAsync(TimeSpan.FromSeconds(2));
        runtime.Hosts.ShouldEqual(0);
    }
}
