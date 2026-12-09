// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Activation.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Activation.for_BackendRuntimes;

public class when_a_shared_backend_fails_after_loading : a_process_tier
{
    bool _healthyStillRunning;
    bool _hostRetired;

    async Task Because()
    {
        var host = Script(
            "host",
            """
            while read cmd system port folder; do
              case "$cmd:$system" in
                load:NotReady)
                  if [ "$occupied" = yes ]; then echo "failed $system already loaded";
                  elif [ "$tried" != yes ]; then
                    occupied=yes; tried=yes; echo "loaded $system"; echo "exited $system not listening";
                  else echo "loaded $system"; fi ;;
                load:Unconfirmed) echo "loaded $system"; echo "exited $system not listening" ;;
                load:*) echo "loaded $system" ;;
                unload:NotReady) occupied=no; echo "unloaded $system" ;;
                unload:Unconfirmed) echo "loaded $system" ;;
                unload:Mail) echo "unloaded $system"; break ;;
                unload:*) echo "unloaded $system" ;;
              esac
            done
            """);
        _options.Execution.Hosts["dotnet"] = new() { Command = host };
        _options.Execution.StopTimeout = TimeSpan.FromMilliseconds(500);
        var package = await LoadBackend();
        using var runtime = new SharedHostBackendRuntime(Options, Logger<SharedHostBackendRuntime>());
        await using var healthy = await runtime.Start(Launch("Mail", package, ExecutionTier.SharedHost, Listen()), CancellationToken.None);
        var notListening = new Uri($"http://127.0.0.1:{BackendReadiness.FreePort(IPAddress.Loopback)}");

        await Assert.ThrowsAsync<BackendStartException>(() => runtime.Start(Launch("NotReady", package, ExecutionTier.SharedHost, notListening), CancellationToken.None));
        await using var restarted = await runtime.Start(Launch("NotReady", package, ExecutionTier.SharedHost, Listen()), CancellationToken.None);
        _healthyStillRunning = !healthy.Exited.IsCompleted && !restarted.Exited.IsCompleted;
        await Assert.ThrowsAsync<BackendStartException>(() => runtime.Start(Launch("Unconfirmed", package, ExecutionTier.SharedHost, notListening), CancellationToken.None));
        _hostRetired = healthy.Exited.IsCompleted && runtime.Hosts == 0;
    }

    [Fact] void should_keep_other_backends_running_if_the_unload_was_confirmed() => _healthyStillRunning.ShouldBeTrue();
    [Fact] void should_retire_the_host_if_the_unload_was_not_confirmed() => _hostRetired.ShouldBeTrue();
}
