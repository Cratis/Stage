// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.MongoDB;
using Cratis.Stage.Host.Invocations;
using Cratis.Stage.Host.Published;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Orleans.Providers.MongoDB.Configuration;
using Xunit;

namespace Cratis.Stage.Host.for_StageOrleansConfiguration;

public class when_configuring_durable_grain_storage
{
    const string Database = "app-shop+silo";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void should_keep_jobs_in_mongodb(bool published)
    {
        var builder = WebApplication.CreateBuilder();
        ConfigureMongoDB(builder, published);

        var storage = Assert.Single(builder.Services, descriptor => descriptor.ServiceType == typeof(IJobsStorage));
        Assert.Equal(typeof(MongoDBJobsStorage), storage.ImplementationType);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void should_keep_jobs_in_the_same_database_as_grains(bool published)
    {
        var builder = WebApplication.CreateBuilder();
        ConfigureMongoDB(builder, published);
        using var app = builder.Build();
        var grainStorage = app.Services.GetRequiredService<IOptionsMonitor<MongoDBGrainStorageOptions>>();
        var jobsStorage = app.Services.GetRequiredService<IOptions<MongoDBJobsStorageOptions>>().Value;
        var resolveDatabase = jobsStorage.DatabaseNameResolver;
        Assert.NotNull(resolveDatabase);
        Assert.Equal(grainStorage.Get(WellKnownGrainStorageProviders.Workflows).DatabaseName, resolveDatabase("workflows", "Default"));
    }

    [Fact]
    public void should_keep_workflow_state_in_the_named_database()
    {
        using var app = PublishedBuilder().Build();
        var storage = app.Services.GetRequiredService<IOptionsMonitor<MongoDBGrainStorageOptions>>();
        Assert.Equal(Database, storage.Get(WellKnownGrainStorageProviders.Workflows).DatabaseName);
    }

    [Fact]
    public void should_treat_the_ledger_as_durable()
    {
        using var app = PublishedBuilder().Build();
        Assert.True(app.Services.GetRequiredService<IOptions<StageInvocationOptions>>().Value.GrainStorageIsDurable);
    }

    [Fact]
    public void should_defer_creating_the_client_until_it_is_resolved()
    {
        var builder = WebApplication.CreateBuilder();

        // This deliberately invalid URI would fail if composition tried to create a client.
        builder.AddStageOrleans(new PublishedGrainStorage("not-a-mongodb-uri", Database));
        using var app = builder.Build();
        var client = Assert.Single(builder.Services, descriptor => descriptor.ServiceType == typeof(IMongoClient));
        Assert.NotNull(client.ImplementationFactory);
        Assert.Null(client.ImplementationInstance);
    }

    [Fact]
    public void should_keep_sandbox_grains_in_memory()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddStageOrleans();
        using var app = builder.Build();
        Assert.False(app.Services.GetRequiredService<IOptions<StageInvocationOptions>>().Value.GrainStorageIsDurable);
        Assert.IsType<InMemoryJobsStorage>(app.Services.GetRequiredService<IJobsStorage>());
    }

    static void ConfigureMongoDB(WebApplicationBuilder builder, bool published)
    {
        builder.Configuration["Stage:Orleans:DatabaseName"] = "sandbox-silo";
        if (published)
        {
            builder.AddStageOrleans(new PublishedGrainStorage("mongodb://localhost:27017", Database));
        }
        else
        {
            builder.Configuration["Stage:Orleans:Storage"] = "MongoDB";
            builder.AddStageOrleans();
        }
    }

    static WebApplicationBuilder PublishedBuilder() =>
        WebApplication.CreateBuilder().AddStageOrleans(new PublishedGrainStorage("mongodb://localhost:27017", Database));
}
