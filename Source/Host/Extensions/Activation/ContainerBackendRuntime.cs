// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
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

    readonly ConcurrentDictionary<string, ContainerInstance> _instances = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public ExecutionTier Tier => ExecutionTier.Container;

    /// <summary>
    /// Gets the name of the container of a launch, which is how it is stopped.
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
    public static IReadOnlyList<string> RunArguments(BackendLaunch launch, ContainerOptions container)
    {
        var arguments = new List<string> { "run", "--rm", "--name", NameOf(launch), "--publish", $"{launch.Address.Host}:{launch.Address.Port}:{ContainerPort}" };
        foreach (var (name, value) in BackendFolders.Environment(launch, $"0.0.0.0:{ContainerPort}")) arguments.AddRange(["--env", $"{name}={value}"]);
        arguments.AddRange(container.Arguments);
        arguments.Add(container.Image);
        return arguments;
    }

    /// <inheritdoc/>
    public async Task<StartedBackend> Start(BackendLaunch launch, CancellationToken cancellationToken)
    {
        var execution = options.Value.Execution;
        if (!execution.Containers.TryGetValue(launch.System, out var container) || container.Image.Length == 0) throw new BackendStartException($"No container is configured for {launch.System}.");

        if (_instances.TryGetValue(launch.System, out var previous))
        {
            await Reconcile(previous, launch.System, execution.StopTimeout, cancellationToken);
            _instances.TryRemove(launch.System, out _);
        }

        var instance = new ContainerInstance(container.Command, $"io.cratis.stage.extension.instance={Guid.NewGuid():N}");
        var info = new ProcessStartInfo(instance.Command);
        foreach (var argument in RunArguments(launch, container)) info.ArgumentList.Add(argument);
        info.ArgumentList.Insert(1, "--label");
        info.ArgumentList.Insert(2, instance.Label);

        var name = NameOf(launch);
        var backend = ProcessBackend.Start(info, execution.StopTimeout, line => ActivationLog.BackendOutput(logger, launch.System, line), stopper: timeout => Stop(instance.Command, name, timeout));
        _instances[launch.System] = instance;
        try
        {
            await BackendReadiness.WaitUntilListening(launch.Address, backend.Exited, execution.StartTimeout, cancellationToken);
            return backend;
        }
        catch
        {
            await backend.DisposeAsync();
            throw;
        }
    }

    static async Task Stop(string command, string name, TimeSpan timeout)
    {
        using var limit = new CancellationTokenSource(timeout);
        var seconds = ((int)Math.Max(1, timeout.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        try
        {
            await RunClient(command, ["stop", "--time", seconds, name], limit.Token);
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            // The stop client was killed. The run client is cleaned up by ProcessBackend.
        }
    }

    static async Task Reconcile(ContainerInstance instance, string system, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            // A dead client does not prove its container is gone. The per-launch label finds only our previous instance, even if the port changes.
            var (status, output) = await RunClient(instance.Command, ["ps", "--all", "--quiet", "--no-trunc", "--filter", $"label={instance.Label}"], limit.Token);
            if (status == 0)
            {
                var ids = output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (ids.Length == 0) return;

                var (removed, _) = await RunClient(instance.Command, ["rm", "--force", "--", .. ids], limit.Token);
                if (removed == 0) return;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BackendStartException($"The previous container for {system} could not be reconciled within {timeout}.");
        }

        throw new BackendStartException($"The previous container for {system} could not be reconciled.");
    }

    static async Task<(int ExitCode, string Output)> RunClient(string command, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(command) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var client = new Process { StartInfo = info };
        try
        {
            if (!client.Start()) throw new BackendStartException($"{command} did not start.");
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            throw new BackendStartException($"{command} could not be started: {exception.Message}", exception);
        }

        try
        {
            var output = client.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = client.StandardError.BaseStream.CopyToAsync(Stream.Null, cancellationToken);
            await Task.WhenAll(output, error, client.WaitForExitAsync(cancellationToken)).WaitAsync(cancellationToken);
            return (client.ExitCode, await output);
        }
        finally
        {
            try
            {
                if (!client.HasExited) client.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // It exited in the meantime.
            }
        }
    }

    sealed record ContainerInstance(string Command, string Label);
}
