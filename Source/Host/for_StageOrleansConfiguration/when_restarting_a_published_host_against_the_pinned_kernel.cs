// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Cratis.Chronicle;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Commands;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.EventSequences;
using Cratis.Stage.Contracts;
using Cratis.Stage.Host.Invocations;
using Cratis.Stage.Host.Published;
using Cratis.Stage.Runtime;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using Xunit;

using ChronicleSequences = Cratis.Chronicle.Contracts.Sequences;

namespace Cratis.Stage.Host.for_StageOrleansConfiguration;

public class when_restarting_a_published_host_against_the_pinned_kernel
{
    static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task should_keep_chronicle_facts_and_the_invocation_ledger_when_configured()
    {
        var address = Environment.GetEnvironmentVariable("STAGE_CHRONICLE_MONGO_CONNECTION");
        var mongoConnection = Environment.GetEnvironmentVariable("STAGE_SILO_MONGO_CONNECTION");
        if (string.IsNullOrWhiteSpace(address) || string.IsNullOrWhiteSpace(mongoConnection))
        {
            return;
        }

        const string itemName = "Restart probe item";
        var eventStore = $"app-restart{Guid.NewGuid():N}";
        var databaseName = $"{eventStore}+silo";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Stage:Published:Storage:Type"] = "MongoDB",
            ["Stage:Published:Storage:ConnectionString"] = mongoConnection
        }).Build();
        var grainStorage = PublishedOptions.From(configuration).GrainStorageFor(eventStore);
        Assert.NotNull(grainStorage);
        Assert.Equal(databaseName, grainStorage.DatabaseName);

        var descriptor = new AbilityDescriptor(new("Warehouse", "RegisterItem", 1), EffectClass.Once, [], "sha256:aaaa");
        var origin = new InvocationOrigin(InvocationOriginKind.ReactionBranch, "Catalog/RegisterItem/branch 1", "item-registered");
        using var mongo = new MongoClient(mongoConnection);
        try
        {
            var (sequence, identity) = await RunHost(async app =>
            {
                var model = EventModelLoader.LoadFromSource("""
                    module Catalog
                      feature Items
                        slice StateChange RegisterItem
                          event ItemRegistered
                            name String
                    """);
                await StageRuntimeRegistrar.RegisterAsync(app.Services, eventStore, model, app.Logger).WaitAsync(Deadline);
                var store = await app.Services.GetRequiredService<IChronicleClient>().GetEventStore(eventStore).WaitAsync(Deadline);
                var services = ((IChronicleServicesAccessor)store.Connection).Services;
                var append = (await services.Sequences.AppendMany(new ChronicleSequences.AppendManyRequest
                {
                    EventStore = store.Name,
                    Namespace = store.Namespace,
                    EventSequenceId = EventSequenceId.Log,
                    EventSourceId = "item",
                    CausedBy = new() { Subject = "stage-probe", Name = "Stage probe", UserName = "stage-probe" },
                    Events = [new() { EventType = new() { Id = "ItemRegistered", Generation = 1 }, Content = JsonSerializer.Serialize(new { name = itemName }) }]
                }).WaitAsync(Deadline)).EnsureSuccess();
                Assert.True(append.IsSuccess, string.Join("; ", append.Errors));
                var invocation = await app.Services.GetRequiredService<IInvocationLedger>().Record(descriptor, origin).WaitAsync(Deadline);
                Assert.True(app.Services.GetRequiredService<IOptions<StageInvocationOptions>>().Value.GrainStorageIsDurable);
                return (Assert.Single(append.SequenceNumbers), invocation.Identity);
            });

            var (restored, ledgerEntries, logTail, logFacts) = await RunHost(async app =>
            {
                var ledger = app.Services.GetRequiredService<IInvocationLedger>();
                var record = await ledger.Get(identity).WaitAsync(Deadline);
                var indexed = await ledger.List().WaitAsync(Deadline);
                var store = await app.Services.GetRequiredService<IChronicleClient>().GetEventStore(eventStore).WaitAsync(Deadline);
                var accessor = (IChronicleServicesAccessor)store.Connection;
                var tail = (await accessor.Services.Sequences.TailSequenceNumber(new ChronicleSequences.TailSequenceNumberRequest
                {
                    EventStore = store.Name,
                    Namespace = store.Namespace,
                    EventSequenceId = EventSequenceId.Log
                }).WaitAsync(Deadline)).EnsureSuccess();
                var facts = (await accessor.Services.Sequences.FromSequenceNumber(new ChronicleSequences.FromSequenceNumberRequest
                {
                    EventStore = store.Name,
                    Namespace = store.Namespace,
                    EventSequenceId = EventSequenceId.Log,
                    FromEventSequenceNumber = sequence
                }).WaitAsync(Deadline)).EnsureSuccess();
                return (record, indexed, tail.SequenceNumber, facts);
            });

            Assert.NotNull(restored);
            Assert.Equal(descriptor.Reference.Capability, restored.Capability);
            Assert.Equal(EffectClass.Once, restored.Effect);
            Assert.Equal(origin, restored.Origin);
            Assert.Contains(ledgerEntries, invocation => invocation.Identity == identity);
            Assert.True(logTail >= sequence);
            var fact = Assert.Single(logFacts);
            Assert.Equal(sequence, fact.Context.SequenceNumber);
            using var content = JsonDocument.Parse(fact.Content);
            Assert.Equal(itemName, content.RootElement.GetProperty("name").GetString());

            using var databases = await mongo.ListDatabaseNamesAsync().WaitAsync(Deadline);
            Assert.Contains(databaseName, await databases.ToListAsync().WaitAsync(Deadline));
            var database = mongo.GetDatabase(databaseName);
            using var collections = await database.ListCollectionNamesAsync().WaitAsync(Deadline);
            var hasDocuments = false;
            foreach (var collection in await collections.ToListAsync().WaitAsync(Deadline))
            {
                if (await database.GetCollection<BsonDocument>(collection).Find(FilterDefinition<BsonDocument>.Empty).AnyAsync().WaitAsync(Deadline))
                {
                    hasDocuments = true;
                    break;
                }
            }

            Assert.True(hasDocuments, "The silo database has no persisted documents.");
        }
        finally
        {
            await mongo.DropDatabaseAsync(databaseName).WaitAsync(Deadline);
        }

        async Task<T> RunHost<T>(Func<WebApplication, Task<T>> exercise)
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            var (siloPort, gatewayPort) = FreePorts();
            builder.Configuration["Stage:Orleans:SiloPort"] = siloPort.ToString(CultureInfo.InvariantCulture);
            builder.Configuration["Stage:Orleans:GatewayPort"] = gatewayPort.ToString(CultureInfo.InvariantCulture);
            builder.AddStageCratis(eventStore, "Stage restart probe");
            builder.Services.PostConfigure<ChronicleAspNetCoreOptions>(options => options.ConnectionString = address);
            builder.Services.AddSingleton<IAbilityCatalog>(new AbilityCatalog([descriptor]));
            builder.Services.AddSingleton<IAbilityBackend, NoAbilityBackend>();

            // This also adds the invocation services with the catalog and backend registered above.
            builder.AddStageOrleans(grainStorage);
            var app = builder.Build();
            try
            {
                await app.StartAsync().WaitAsync(Deadline);
                return await exercise(app);
            }
            finally
            {
                try
                {
                    await app.StopAsync().WaitAsync(Deadline);
                }
                finally
                {
                    await app.DisposeAsync().AsTask().WaitAsync(Deadline);
                }
            }
        }
    }

    static (int Silo, int Gateway) FreePorts()
    {
        using var silo = new TcpListener(IPAddress.Loopback, 0);
        using var gateway = new TcpListener(IPAddress.Loopback, 0);
        silo.Start();
        gateway.Start();
        return (((IPEndPoint)silo.LocalEndpoint).Port, ((IPEndPoint)gateway.LocalEndpoint).Port);
    }
}
