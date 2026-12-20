// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using Cratis.Choreography;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Inbound;
using Microsoft.Extensions.Options;
using Orleans.Hosting;
using Orleans.Runtime;
using Orleans.Runtime.Hosting;
using Orleans.Storage;
using Xunit;

namespace Cratis.Stage.Host.Extensions.for_GrainInboundDeliveries;

public class when_admission_is_interrupted : Specification
{
    const string SpecStorage = "inbound-admission-spec";

    IHost _host = null!;
    IInboundDeliveries _deliveries = null!;
    InboundDelivery _request = null!;
    InboundDelivery? _saved;
    IReadOnlyList<InboundDelivery> _dueBeforeRedelivery = null!;
    InboundReceipt _redelivery = null!;
    IReadOnlyList<InboundDelivery> _due = null!;
    InboundReceipt _settledReplay = null!;
    int _openAfterSettlement;

    async Task Establish()
    {
        var options = new ExtensionOptions();
        _host = Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder()
            .ConfigureLogging(logging => logging.ClearProviders())
            .ConfigureServices(services =>
            {
                services.AddSingleton(Options.Create(options));
                services.AddSingleton(TimeProvider.System);
                services.AddSingleton<IInboundDeliveries, GrainInboundDeliveries>();
            })
            .UseOrleans(silo =>
            {
                silo.UseLocalhostClustering(FreePort(), FreePort(), serviceId: SpecStorage, clusterId: SpecStorage);
                silo.AddMemoryGrainStorage(SpecStorage);
                silo.Services.AddGrainStorage(WellKnownGrainStorageProviders.Workflows, (services, _) =>
                    new interruptible_storage(services.GetRequiredKeyedService<IGrainStorage>(SpecStorage)));
            })
            .Build();
        await _host.StartAsync();

        _deliveries = _host.Services.GetRequiredService<IInboundDeliveries>();
        _request = new InboundDelivery("Payments/webhook", "Payments", "POST", "/webhook", string.Empty, [], [1, 2, 3], DateTimeOffset.UtcNow);
        await _deliveries.Receive(_request with { Received = _request.Received - options.Inbound.ReplayWindow - TimeSpan.FromMinutes(1) });
        await _deliveries.Settle(_request.Id, InboundOutcome.Delivered, 200, "ok");

        ((interruptible_storage)_host.Services.GetRequiredKeyedService<IGrainStorage>(WellKnownGrainStorageProviders.Workflows)).InterruptNextIndexWrite();
        var failure = await Record.ExceptionAsync(() => _deliveries.Receive(_request));
        Assert.IsType<IOException>(failure?.GetBaseException());
        _saved = await _deliveries.Get(_request.Id);
        _dueBeforeRedelivery = await _deliveries.Due(_request.Received);
    }

    async Task Because()
    {
        var replay = _request with { Received = _request.Received.AddSeconds(1) };
        _redelivery = await _deliveries.Receive(replay);
        await _deliveries.Receive(replay);
        await _host.Services.GetRequiredService<IGrainFactory>().GetGrain<IManagementGrain>(0).ForceActivationCollection(TimeSpan.Zero);
        _due = await _deliveries.Due(_request.Received);
        await _deliveries.Settle(_request.Id, InboundOutcome.Delivered, 200, "ok");
        _settledReplay = await _deliveries.Receive(replay);
        _openAfterSettlement = await _deliveries.CountOpen();
    }

    async Task Destroy()
    {
        await _host.StopAsync();
        _host.Dispose();
    }

    static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    [Fact] void should_have_persisted_the_current_delivery_without_admitting_it() => (_saved?.Received == _request.Received && _dueBeforeRedelivery.Count == 0).ShouldBeTrue();
    [Fact] void should_acknowledge_the_redelivery_as_a_replay() => _redelivery.Replay.ShouldBeTrue();
    [Fact] void should_dispatch_the_current_delivery_only_once() => _due.Single().Received.ShouldEqual(_request.Received);
    [Fact] void should_not_readmit_the_settled_delivery_on_replay() => (_settledReplay.Replay && _openAfterSettlement == 0).ShouldBeTrue();

    sealed class interruptible_storage(IGrainStorage inner) : IGrainStorage
    {
        int _interruptNextIndexWrite;

        public void InterruptNextIndexWrite() => Interlocked.Exchange(ref _interruptNextIndexWrite, 1);

        public Task ReadStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState) => inner.ReadStateAsync(stateName, grainId, grainState);

        public Task WriteStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState) =>
            grainState.State is InboundIndexState && Interlocked.Exchange(ref _interruptNextIndexWrite, 0) == 1
                ? Task.FromException(new IOException("Interrupted index write."))
                : inner.WriteStateAsync(stateName, grainId, grainState);

        public Task ClearStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState) => inner.ClearStateAsync(stateName, grainId, grainState);
    }
}
