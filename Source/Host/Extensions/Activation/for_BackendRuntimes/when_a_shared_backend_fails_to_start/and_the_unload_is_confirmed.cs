// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Activation.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Activation.for_BackendRuntimes.when_a_shared_backend_fails_to_start;

public class and_the_unload_is_confirmed : a_process_tier
{
    bool _bothRunning;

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
                load:*) echo "loaded $system" ;;
                unload:NotReady) occupied=no; echo "unloaded $system" ;;
                unload:*) echo "unloaded $system" ;;
              esac
            done
            """);
        _options.Execution.Hosts["dotnet"] = new() { Command = host };
        var package = await LoadBackend();
        using var runtime = new SharedHostBackendRuntime(Options, Logger<SharedHostBackendRuntime>());
        await using var healthy = await runtime.Start(Launch("Mail", package, ExecutionTier.SharedHost, Listen()), CancellationToken.None);
        var notListening = new Uri($"http://127.0.0.1:{BackendReadiness.FreePort(IPAddress.Loopback)}");

        await Assert.ThrowsAsync<BackendStartException>(() => runtime.Start(Launch("NotReady", package, ExecutionTier.SharedHost, notListening), CancellationToken.None));
        await using var restarted = await runtime.Start(Launch("NotReady", package, ExecutionTier.SharedHost, Listen()), CancellationToken.None);
        _bothRunning = !healthy.Exited.IsCompleted && !restarted.Exited.IsCompleted;
    }

    [Fact] void should_allow_retry_without_stopping_the_other_backend() => _bothRunning.ShouldBeTrue();
}
