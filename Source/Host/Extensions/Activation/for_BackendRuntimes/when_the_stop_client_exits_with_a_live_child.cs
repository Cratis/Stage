// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Activation.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Activation.for_BackendRuntimes;

public class when_the_stop_client_exits_with_a_live_child : a_process_tier
{
    bool _childDisconnected;

    async Task Because()
    {
        using var childListener = new TcpListener(IPAddress.Loopback, 0);
        childListener.Start();
        var childPort = ((IPEndPoint)childListener.LocalEndpoint).Port;
        var pidFile = Path.Combine(_scripts, "child-pid");
        var docker = Script(
            "docker",
            $"""
            case "$1" in
              create) echo aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa ;;
              start|run) exec sleep 300 ;;
              stop)
                # The child retains the client's pipes and a socket after the wrapper exits.
                /bin/bash -c 'exec 3<>/dev/tcp/127.0.0.1/{childPort}; exec sleep 300' &
                echo "$!" > "{pidFile}"
                exit 0 ;;
            esac
            """);
        _options.Execution.StopTimeout = TimeSpan.FromSeconds(2);
        _options.Execution.Containers["Mail"] = new() { Command = docker, Image = "mail:1" };
        var launch = Launch("Mail", await LoadBackend(), ExecutionTier.Container, Listen());
        var backend = await new ContainerBackendRuntime(Options, Logger<ContainerBackendRuntime>()).Start(launch, CancellationToken.None);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        try
        {
            var stop = backend.DisposeAsync().AsTask();
            using var child = await childListener.AcceptTcpClientAsync(deadline.Token);
            await stop.WaitAsync(deadline.Token);
            try
            {
                _childDisconnected = await child.GetStream().ReadAsync(new byte[1], deadline.Token) == 0;
            }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested)
            {
                // An orphan can hold the connection open until the specification cleans it up.
            }
        }
        finally
        {
            if (File.Exists(pidFile))
            {
                var pid = int.Parse(await File.ReadAllTextAsync(pidFile), CultureInfo.InvariantCulture);
                try
                {
                    using var child = Process.GetProcessById(pid);
                    if (!child.HasExited) child.Kill();
                }
                catch (ArgumentException)
                {
                    // The child was already reaped.
                }
            }
        }
    }

    [Fact] void should_terminate_the_orphaned_child_within_the_stop_deadline() => _childDisconnected.ShouldBeTrue();
}
