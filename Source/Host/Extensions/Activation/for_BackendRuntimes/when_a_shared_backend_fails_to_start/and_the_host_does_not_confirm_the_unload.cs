// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Activation.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Activation.for_BackendRuntimes.when_a_shared_backend_fails_to_start;

public class and_the_host_does_not_confirm_the_unload : a_process_tier
{
    bool _hostExited;

    async Task Because()
    {
        var pid = Path.Combine(_scripts, "host.pid");

        // Keep running after stdin closes so that retiring the host requires killing it.
        var host = Script(
            "host",
            $"""
            echo $$ > "{pid}"
            while read cmd system port folder; do
              case "$cmd:$system" in
                load:NotReady) echo "loaded $system"; echo "exited $system not listening" ;;
                load:*) echo "loaded $system" ;;
                unload:NotReady) echo "loaded $system" ;;
                unload:*) echo "unloaded $system" ;;
              esac
            done
            exec sleep 15
            """);
        _options.Execution.Hosts["dotnet"] = new() { Command = host };
        _options.Execution.StopTimeout = TimeSpan.FromMilliseconds(250);
        var package = await LoadBackend();
        using var runtime = new SharedHostBackendRuntime(Options, Logger<SharedHostBackendRuntime>());
        await using var healthy = await runtime.Start(Launch("Mail", package, ExecutionTier.SharedHost, Listen()), CancellationToken.None);
        using var process = Process.GetProcessById(int.Parse(await File.ReadAllTextAsync(pid), CultureInfo.InvariantCulture));
        var notListening = new Uri($"http://127.0.0.1:{BackendReadiness.FreePort(IPAddress.Loopback)}");

        await Assert.ThrowsAsync<BackendStartException>(() => runtime.Start(Launch("NotReady", package, ExecutionTier.SharedHost, notListening), CancellationToken.None));
        _hostExited = process.HasExited;
    }

    [Fact] void should_wait_for_the_killed_host_to_exit_before_failing_startup() => _hostExited.ShouldBeTrue();
}
