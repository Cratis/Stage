// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Chronicle;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Commands;
using Cratis.Chronicle.EventSequences;
using Cratis.Chronicle.Projections;
using Cratis.Stage.Contracts;
using Cratis.Stage.Runtime;
using Grpc.Core;
using Microsoft.Extensions.Options;
using Xunit;

using ChronicleReadModels = Cratis.Chronicle.Contracts.ReadModels;
using ChronicleSequences = Cratis.Chronicle.Contracts.Sequences;

namespace Cratis.Stage.Host.for_CratisServiceConfiguration;

public class when_reconnecting_against_the_pinned_kernel
{
    [Fact]
    public async Task should_keep_stage_projections_updating_when_configured()
    {
        var address = Environment.GetEnvironmentVariable("STAGE_CHRONICLE_MONGO_CONNECTION");
        if (string.IsNullOrWhiteSpace(address))
        {
            return;
        }

        var name = $"StageReconnect{Guid.NewGuid():N}";
        var builder = WebApplication.CreateBuilder();
        builder.AddStageCratis(name, "Stage reconnect probe");

        // The ASP.NET Core client is built from ChronicleAspNetCoreOptions, not IOptions<ChronicleOptions>.
        builder.Services.PostConfigure<ChronicleAspNetCoreOptions>(options => options.ConnectionString = address);
        await using var app = builder.Build();
        var options = app.Services.GetRequiredService<IOptions<ChronicleAspNetCoreOptions>>().Value;
        Assert.False(options.AutoDiscoverAndRegister);
        var client = app.Services.GetRequiredService<IChronicleClient>();
        var model = EventModelLoader.LoadFromSource("""
            module Catalog
              feature Items
                slice StateChange RegisterItem
                  event ItemRegistered
                    name String
                slice StateView Summary
                  readmodel SummaryModel
                    name String
                  projection Summary => SummaryModel
                    from ItemRegistered key $eventSourceId
                      name = name
            """);
        await StageRuntimeRegistrar.RegisterAsync(app.Services, name, model, app.Logger);
        var store = await client.GetEventStore(name);
        var definitions = StageChronicleDefinitions.Build(model, EventSequenceId.Log);
        var readModel = Assert.Single(definitions.ReadModels);
        var projection = Assert.Single(definitions.Projections);
        var handler = new ProjectionHandler(store, projection.Identifier, typeof(object), readModel.ContainerName, EventSequenceId.Log);
        await handler.WaitTillSubscribed(TimeSpan.FromSeconds(60));
        await AppendAndAssert("Before reconnect");

        var connectionId = store.Connection.Lifecycle.ConnectionId;

        // Invalidate the lifecycle through its public API. Connect must establish a new transport and
        // execute the real OnConnected registrations, not merely raise a substitute's event.
        await store.Connection.Lifecycle.Disconnected();
        await store.Connection.Connect();
        Assert.NotEqual(connectionId, store.Connection.Lifecycle.ConnectionId);
        await AcrossSupersedingReconnects(async () =>
        {
            await handler.WaitTillSubscribed(TimeSpan.FromSeconds(60));
            await AppendAndAssert("After reconnect");
        });

        // Replacing a live session makes the Chronicle 19.208.0 client take the end of the stream it tore down
        // itself for a lost session, so its watchdog can replace the fresh connection once more a second or two
        // later (Cratis/Stage#1231). A call caught by that replacement fails on the channel being disposed. What
        // Stage owns is that its definitions are registered again on every connection and its projections keep
        // updating, so the work is repeated until a connection carries it through. Remove this, and assert the
        // connection is established right after Connect, once the client no longer reconnects on its own teardown.
        async Task AcrossSupersedingReconnects(Func<Task> work)
        {
            var deadline = DateTimeOffset.UtcNow.AddSeconds(60);
            while (true)
            {
                try
                {
                    await work();
                    return;
                }
                catch (Exception exception) when (IsReplacedConnection(exception) && DateTimeOffset.UtcNow < deadline)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(250));
                }
            }
        }

        static bool IsReplacedConnection(Exception exception) =>
            exception is ObjectDisposedException or RpcException { StatusCode: StatusCode.Cancelled or StatusCode.Unavailable };

        async Task AppendAndAssert(string value)
        {
            // Resolved per call, as the runtime does: the services belong to one channel and a reconnect disposes it.
            IServices Contracts() => ((IChronicleServicesAccessor)store.Connection).Services;
            var append = (await Contracts().Sequences.AppendMany(new ChronicleSequences.AppendManyRequest
            {
                EventStore = store.Name,
                Namespace = store.Namespace,
                EventSequenceId = EventSequenceId.Log,
                EventSourceId = "item",
                CausedBy = new() { Subject = "stage-probe", Name = "Stage probe", UserName = "stage-probe" },
                Events = [new() { EventType = new() { Id = "ItemRegistered", Generation = 1 }, Content = JsonSerializer.Serialize(new { name = value }) }]
            })).EnsureSuccess();
            Assert.True(append.IsSuccess, string.Join("; ", append.Errors));
            await handler.WaitTillReachesEventSequenceNumber(Assert.Single(append.SequenceNumbers), TimeSpan.FromSeconds(60));
            Assert.Empty(await handler.GetFailedPartitions());
            var instances = await Contracts().ReadModels.GetInstances(new ChronicleReadModels.GetInstancesRequest
            {
                EventStore = store.Name,
                Namespace = store.Namespace,
                ReadModel = readModel.Type.Identifier,
                Page = 0,
                PageSize = 10
            });
            using var document = JsonDocument.Parse(Assert.Single(instances.Instances));
            var instance = document.RootElement;
            Assert.Equal(value, instance.GetProperty("name").GetString());
        }
    }
}
