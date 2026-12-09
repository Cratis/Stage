// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Activation.given;
using Cratis.Stage.Host.Extensions.given;
using Cratis.Stage.Host.Extensions.Packages;
using Cratis.Stage.Host.Extensions.Packages.given;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Activation.for_BackendRuntimes;

public class when_a_container_stop_stalls : a_process_tier
{
    const string ContainerId = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    static readonly TimeSpan _deadline = TimeSpan.FromSeconds(5);
    BackendState _afterSweep;
    bool _stopClientExited;
    bool _replacementRan;

    async Task Because()
    {
        _options.Execution.StopTimeout = TimeSpan.FromSeconds(1);
        _options.Execution.Containers["Mail"] = new() { Command = ContainerClient(), Image = "mail:1" };
        await LoadBackend();
        var packages = new ExtensionPackages(_result, new Dictionary<string, string> { ["Mail"] = PackageFixtures.Reference });
        var time = new ManualTime();
        await using var activator = new ExtensionActivator(new(packages, null, Options), [RuntimeWithReadinessListener()], Options, time, Logger<ExtensionActivator>());

        var firstRun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondRun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new FileSystemWatcher(_scripts, "*-run");
        watcher.Created += (_, file) =>
        {
            if (file.Name == "first-run") firstRun.TrySetResult();
            if (file.Name == "second-run") secondRun.TrySetResult();
        };
        watcher.EnableRaisingEvents = true;
        await activator.Activate("Mail", ActivationReason.Invocation, CancellationToken.None);
        await firstRun.Task.WaitAsync(_deadline, TimeProvider.System);

        time.Advance(_options.Execution.IdleTimeout);
        var sweep = activator.Sweep(CancellationToken.None);
        try
        {
            await sweep.WaitAsync(_deadline, TimeProvider.System);
            _afterSweep = activator.Status().Single().State;
            using var client = StopClient();
            if (client is not null)
            {
                using var limit = new CancellationTokenSource(_deadline, TimeProvider.System);
                try
                {
                    await client.WaitForExitAsync(limit.Token);
                }
                catch (OperationCanceledException)
                {
                    // Record whether the stalled client survived eviction.
                }
            }

            _stopClientExited = client?.HasExited != false;
            var replacement = await activator.Activate("Mail", ActivationReason.Invocation, CancellationToken.None).WaitAsync(_deadline, TimeProvider.System);
            if (replacement.Endpoint is not null)
            {
                await secondRun.Task.WaitAsync(_deadline, TimeProvider.System);
                _replacementRan = true;
            }
        }
        finally
        {
            // A regression must not leave the deliberately stalled client running or hold the slot during disposal.
            using var client = StopClient();
            if (client is { HasExited: false }) client.Kill(entireProcessTree: true);
        }
    }

    [Fact] void should_finish_idle_eviction() => _afterSweep.ShouldEqual(BackendState.Inactive);
    [Fact] void should_terminate_the_stalled_stop_client() => _stopClientExited.ShouldBeTrue();
    [Fact] void should_let_the_next_call_start_after_removing_the_previous_container() => _replacementRan.ShouldBeTrue();

    IBackendRuntime RuntimeWithReadinessListener()
    {
        var container = new ContainerBackendRuntime(Options, Logger<ContainerBackendRuntime>());
        var runtime = Substitute.For<IBackendRuntime>();
        runtime.Tier.Returns(container.Tier);
        runtime.Start(Arg.Any<BackendLaunch>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var launch = call.ArgAt<BackendLaunch>(0);
            var listener = new TcpListener(IPAddress.Loopback, launch.Address.Port);
            listener.Start();
            _listeners.Add(listener);
            return container.Start(launch, call.ArgAt<CancellationToken>(1));
        });
        return runtime;
    }

    string ContainerClient() => Script(
        "docker",
        $$"""
        cd "{{_scripts}}" || exit 1
        case "$1" in
          create|run)
            test ! -e container || exit 1
            echo "$3" > container
            if [ -e first-run ]; then : > second-run; else : > first-run; fi
            if [ "$1" = run ]; then exec sleep 300; fi
            echo {{ContainerId}} ;;
          start) exec sleep 300 ;;
          stop)
            if [ -e stop-pid ]; then rm -f container; exit 0; fi
            echo "$$" > stop-pid
            exec sleep 300 ;;
          ps)
            if [ -e container ]; then echo {{ContainerId}}; fi ;;
          rm)
            test "$4" = {{ContainerId}} || exit 1
            rm container ;;
        esac
        """);

    Process? StopClient()
    {
        var pid = int.Parse(File.ReadAllText(Path.Combine(_scripts, "stop-pid")), System.Globalization.CultureInfo.InvariantCulture);
        try
        {
            return Process.GetProcessById(pid);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
