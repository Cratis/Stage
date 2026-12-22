// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Connections;
using Orleans.Configuration;

namespace Cratis.Stage.Host.for_StageOrleansConfiguration.given;

/// <summary>
/// Starts a host with a local silo on ports that are free.
/// </summary>
/// <remarks>
/// A free port has to be released before the silo can bind it, so another process can take it in between. Only that failure is tried again.
/// </remarks>
static class a_local_silo
{
    const int Attempts = 5;

    /// <summary>
    /// Builds and starts a host, and does it again with new ports when an address is already in use.
    /// </summary>
    /// <param name="build">Builds the host for a silo port and a gateway port.</param>
    /// <typeparam name="THost">The type of host.</typeparam>
    /// <returns>The started host.</returns>
    public static async Task<THost> Start<THost>(Func<int, int, THost> build)
        where THost : IHost
    {
        for (var attempt = 1; ; attempt++)
        {
            var (siloPort, gatewayPort) = FreePorts();
            var host = build(siloPort, gatewayPort);
            try
            {
                await host.StartAsync();
                return host;
            }
            catch (Exception exception) when (attempt < Attempts && IsAddressInUse(exception))
            {
                if (host is IAsyncDisposable disposable)
                {
                    await disposable.DisposeAsync();
                }
                else
                {
                    host.Dispose();
                }
            }
        }
    }

    /// <summary>
    /// Makes the silo listen on the given ports and form a cluster of its own.
    /// </summary>
    /// <param name="services">The services of the host.</param>
    /// <param name="siloPort">The silo port.</param>
    /// <param name="gatewayPort">The gateway port.</param>
    public static void ListenOn(IServiceCollection services, int siloPort, int gatewayPort)
    {
        services.Configure<EndpointOptions>(options =>
        {
            options.SiloPort = siloPort;
            options.GatewayPort = gatewayPort;
        });
        services.Configure<DevelopmentClusterMembershipOptions>(options => options.PrimarySiloEndpoint = new IPEndPoint(IPAddress.Loopback, siloPort));
    }

    // Both listeners are held until both ports are known, so the ports always differ.
    static (int Silo, int Gateway) FreePorts()
    {
        using var silo = new TcpListener(IPAddress.Loopback, 0);
        using var gateway = new TcpListener(IPAddress.Loopback, 0);
        silo.Start();
        gateway.Start();
        return (((IPEndPoint)silo.LocalEndpoint).Port, ((IPEndPoint)gateway.LocalEndpoint).Port);
    }

    static bool IsAddressInUse(Exception exception) => exception switch
    {
        AddressInUseException or SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse } => true,
        AggregateException aggregate => aggregate.InnerExceptions.Any(IsAddressInUse),
        _ => exception.InnerException is { } inner && IsAddressInUse(inner)
    };
}
