// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Options;

namespace Cratis.Stage.Host.Extensions.Activation;

/// <summary>
/// Runs a backend in a container of its own, from the image the deployment configures for the system.
/// </summary>
/// <param name="options">The <see cref="ExtensionOptions"/>.</param>
/// <param name="logger">The logger.</param>
public sealed class ContainerBackendRuntime(IOptions<ExtensionOptions> options, ILogger<ContainerBackendRuntime> logger) : IBackendRuntime
{
    /// <summary>
    /// The port a backend listens on inside its container.
    /// </summary>
    public const int ContainerPort = 8080;

    static readonly TimeSpan _clientCleanupTimeout = TimeSpan.FromSeconds(1);

    readonly ConcurrentDictionary<string, ContainerInstance> _instances = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public ExecutionTier Tier => ExecutionTier.Container;

    /// <summary>
    /// Gets the name of the container of a launch.
    /// </summary>
    /// <param name="launch">The <see cref="BackendLaunch"/>.</param>
    /// <returns>The container name.</returns>
    public static string NameOf(BackendLaunch launch) => $"stage-extension-{launch.System.ToLowerInvariant()}-{launch.Address.Port}";

    /// <summary>
    /// Gets the arguments of <c lang="text">run</c>.
    /// </summary>
    /// <param name="launch">The <see cref="BackendLaunch"/>.</param>
    /// <param name="container">The system's <see cref="ContainerOptions"/>.</param>
    /// <returns>The arguments, one by one, so no shell reads them.</returns>
    public static IReadOnlyList<string> RunArguments(BackendLaunch launch, ContainerOptions container) => LaunchArguments(launch, container, "run");

    /// <inheritdoc/>
    public async Task<StartedBackend> Start(BackendLaunch launch, CancellationToken cancellationToken) =>
        (await Start(launch, assignHostPort: false, cancellationToken)).Backend;

    internal Task<(StartedBackend Backend, Uri Address)> StartWithAssignedPort(BackendLaunch launch, CancellationToken cancellationToken) =>
        Start(launch, assignHostPort: true, cancellationToken);

    static List<string> LaunchArguments(BackendLaunch launch, ContainerOptions container, string verb, bool assignHostPort = false)
    {
        var hostPort = assignHostPort ? string.Empty : launch.Address.Port.ToString(CultureInfo.InvariantCulture);
        var containerName = assignHostPort ? $"stage-extension-{launch.System.ToLowerInvariant()}-{Guid.NewGuid():N}" : NameOf(launch);
        var arguments = new List<string> { verb, "--rm", "--name", containerName, "--publish", $"{launch.Address.Host}:{hostPort}:{ContainerPort}" };
        foreach (var (name, value) in BackendFolders.Environment(launch, $"0.0.0.0:{ContainerPort}")) arguments.AddRange(["--env", $"{name}={value}"]);
        arguments.AddRange(container.Arguments);
        arguments.Add(container.Image);
        return arguments;
    }

    static Uri WithAssignedPort(BackendLaunch launch, string value)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is <= 0 or > IPEndPoint.MaxPort)
        {
            throw new BackendStartException($"The container client reported an invalid assigned host port for {launch.System}.");
        }

        return new UriBuilder(launch.Address) { Port = port }.Uri;
    }

    static bool IsContainerId(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigitLower);

    static void KillProcessGroup(int pid)
    {
        const int sigKill = 9;
        const int noSuchProcess = 3;

        // StartDetached makes the client the session leader. Its group can outlive the wrapper and still hold the pipes.
        if (Kill(-pid, sigKill) == 0) return;
        var error = Marshal.GetLastPInvokeError();
        if (error != noSuchProcess) throw new Win32Exception(error);
    }

    [SuppressMessage("Interoperability", "SYSLIB1054", Justification = "The signature is blittable and does not require enabling unsafe compilation in the host.")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    static extern int Kill(int pid, int signal);

    async Task<(StartedBackend Backend, Uri Address)> Start(BackendLaunch launch, bool assignHostPort, CancellationToken cancellationToken)
    {
        var execution = options.Value.Execution;
        if (!execution.Containers.TryGetValue(launch.System, out var container) || container.Image.Length == 0) throw new BackendStartException($"No container is configured for {launch.System}.");

        if (_instances.TryGetValue(launch.System, out var previous))
        {
            await Reconcile(previous, launch.System, execution.StopTimeout, cancellationToken);
            _instances.TryRemove(launch.System, out _);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(execution.StartTimeout);
        var address = launch.Address;
        var awaitingAssignedPort = false;
        try
        {
            var instance = await Create(launch, container, assignHostPort, limit.Token);
            _instances[launch.System] = instance;
            ProcessBackend? backend = null;
            try
            {
                limit.Token.ThrowIfCancellationRequested();
                var info = new ProcessStartInfo(instance.Command);
                foreach (var argument in new[] { "start", "--attach", "--", instance.Id }) info.ArgumentList.Add(argument);

                backend = ProcessBackend.Start(
                    info,
                    execution.StopTimeout,
                    line => ActivationLog.BackendOutput(logger, launch.System, line),
                    stopper: timeout => Stop(instance, launch.System, timeout));
                if (assignHostPort)
                {
                    awaitingAssignedPort = true;
                    address = await ReadAssignedAddress(instance, launch, backend.Exited, limit.Token);
                    awaitingAssignedPort = false;
                }

                await BackendReadiness.WaitUntilListening(address, backend.Exited, execution.StartTimeout, limit.Token);
                return (backend, address);
            }
            catch
            {
                await CleanUpFailedStart(instance, launch.System, backend, execution.StopTimeout);
                throw;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && limit.IsCancellationRequested)
        {
            throw new BackendStartException(awaitingAssignedPort
                ? $"The container client did not report an assigned host port for {launch.System} within {execution.StartTimeout}."
                : $"The backend did not listen on {address} within {execution.StartTimeout}.");
        }
    }

    async Task<ContainerInstance> Create(BackendLaunch launch, ContainerOptions container, bool assignHostPort, CancellationToken cancellationToken)
    {
        // Do not attach or start until the daemon has given us the full ID. A name or label can identify someone else's container.
        var arguments = LaunchArguments(launch, container, "create", assignHostPort);
        arguments.InsertRange(1, ["--label", $"io.cratis.stage.extension.instance={Guid.NewGuid():N}"]);
        var (status, output) = await RunClient(container.Command, arguments, launch.System, cancellationToken, logErrors: true);
        if (status != 0)
        {
            throw new BackendStartException($"The backend exited before it listened on {launch.Address}: The process exited with code {status}.");
        }
        var id = output.Trim();
        if (!IsContainerId(id))
        {
            throw new BackendStartException($"The container client did not report a full container ID for {launch.System}.");
        }

        return new(container.Command, id);
    }

    async Task<Uri> ReadAssignedAddress(ContainerInstance instance, BackendLaunch launch, Task<string> exited, CancellationToken cancellationToken)
    {
        var format = $$$"""{{if .State.Running}}{{range index .NetworkSettings.Ports "{{{ContainerPort}}}/tcp"}}{{if eq .HostIp "{{{launch.Address.DnsSafeHost}}}"}}{{.HostPort}}{{break}}{{end}}{{end}}{{end}}""";
        while (true)
        {
            if (exited.IsCompleted) throw new BackendStartException($"The container for {launch.System} exited before its assigned host port was available: {await exited}");

            var (status, output) = await RunClient(instance.Command, ["inspect", "--type", "container", "--format", format, "--", instance.Id], launch.System, cancellationToken, logErrors: true);
            if (status != 0) throw new BackendStartException($"Could not inspect the assigned host port for {launch.System}: the container client exited with code {status}.");

            var value = output.Trim();
            if (value.Length > 0) return WithAssignedPort(launch, value);

            // The attached start is asynchronous; inspect is empty until the daemon starts the container.
            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        }
    }

    async Task CleanUpFailedStart(ContainerInstance instance, string system, ProcessBackend? backend, TimeSpan timeout)
    {
        try
        {
            if (backend is not null) await backend.DisposeAsync();
        }
        catch (Exception exception)
        {
            ActivationLog.StopFailed(logger, system, exception);
        }

        try
        {
            await Reconcile(instance, system, timeout, CancellationToken.None);
            _instances.TryRemove(system, out _);
        }
        catch (Exception exception)
        {
            // Keep the ID so a later activation must reconcile this container before creating another.
            ActivationLog.StopFailed(logger, system, exception);
        }
    }

    async Task Stop(ContainerInstance instance, string system, TimeSpan timeout)
    {
        using var limit = new CancellationTokenSource(timeout);
        var seconds = ((int)Math.Max(1, timeout.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        try
        {
            await RunClient(instance.Command, ["stop", "--time", seconds, instance.Id], system, limit.Token);
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            // Stop client cleanup was attempted. The attached client is cleaned up by ProcessBackend.
        }
    }

    async Task Reconcile(ContainerInstance instance, string system, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            // The container may already have been auto-removed. Never act on an ID returned by the listing.
            var (status, output) = await RunClient(instance.Command, ["ps", "--all", "--quiet", "--no-trunc", "--filter", $"id={instance.Id}"], system, limit.Token);
            var listed = output.Trim();
            if (status == 0 && listed.Length == 0) return;
            if (status == 0 && listed == instance.Id)
            {
                var (removed, _) = await RunClient(instance.Command, ["rm", "--force", "--", instance.Id], system, limit.Token);
                if (removed == 0) return;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BackendStartException($"The previous container for {system} could not be reconciled within {timeout}.");
        }

        throw new BackendStartException($"The previous container for {system} could not be reconciled.");
    }

    async Task<(int ExitCode, string Output)> RunClient(string command, IReadOnlyList<string> arguments, string system, CancellationToken cancellationToken, bool logErrors = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(command)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StartDetached = !OperatingSystem.IsWindows()
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        var client = new Process { StartInfo = info };
        var cleanupOwnsClient = false;
        try
        {
            try
            {
                if (!client.Start()) throw new BackendStartException($"{command} did not start.");
            }
            catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
            {
                throw new BackendStartException($"{command} could not be started: {exception.Message}", exception);
            }

            var pid = client.Id;
            try
            {
                var output = client.StandardOutput.ReadToEndAsync(cancellationToken);
                var error = logErrors
                    ? LogErrors(client.StandardError, system, cancellationToken)
                    : client.StandardError.BaseStream.CopyToAsync(Stream.Null, cancellationToken);
                await Task.WhenAll(output, error, client.WaitForExitAsync(cancellationToken)).WaitAsync(cancellationToken);
                return (client.ExitCode, await output);
            }
            catch
            {
                cleanupOwnsClient = true;
                await CleanUpClient(client, pid, system);
                throw;
            }
        }
        finally
        {
            if (!cleanupOwnsClient) client.Dispose();
        }
    }

    async Task LogErrors(StreamReader errors, string system, CancellationToken cancellationToken)
    {
        while (await errors.ReadLineAsync(cancellationToken) is { } line)
        {
            ActivationLog.BackendOutput(logger, system, line);
        }
    }

    async Task CleanUpClient(Process client, int pid, string system)
    {
        // Tree enumeration can block. Let the worker keep the process handle if the cleanup wait expires.
        var cleanup = Task.Run(() =>
        {
            try
            {
                using (client)
                {
                    if (OperatingSystem.IsWindows()) client.Kill(entireProcessTree: true);
                    else KillProcessGroup(pid);
                }
            }
            catch (Exception exception)
            {
                ActivationLog.StopFailed(logger, system, exception);
            }
        });
        try
        {
            await cleanup.WaitAsync(_clientCleanupTimeout, TimeProvider.System);
        }
        catch (TimeoutException exception)
        {
            ActivationLog.StopFailed(logger, system, exception);
        }
    }

    sealed record ContainerInstance(string Command, string Id);
}
