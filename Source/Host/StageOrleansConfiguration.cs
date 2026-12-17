// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.Choreography.Chronicle.Hosting;
using Cratis.Choreography.Hosting;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.MongoDB;
using Cratis.Choreography.Storage.MongoDB.Jobs;
using Cratis.Choreography.Storage.MongoDB.Serialization;
using Cratis.Stage.Host.Extensions;
using Cratis.Stage.Host.Invocations;
using Cratis.Stage.Host.Published;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MongoDB.Driver;
using Orleans.Configuration;
using Orleans.Hosting;

namespace Cratis.Stage.Host;

/// <summary>
/// Extension methods for hosting the Orleans silo that runs jobs, event-sourced state machines and workflows in the Stage host.
/// </summary>
public static class StageOrleansConfiguration
{
    /// <summary>
    /// The default silo-to-silo port. It differs from the Orleans default (11111) the co-hosted Chronicle kernel binds in the same container.
    /// </summary>
    public const int DefaultSiloPort = 21111;

    /// <summary>
    /// The default gateway port. It differs from the Orleans default (30000) the co-hosted Chronicle kernel binds in the same container.
    /// </summary>
    public const int DefaultGatewayPort = 31000;

    /// <summary>
    /// The cluster and service id of the Stage silo, distinct from the Chronicle kernel's own cluster.
    /// </summary>
    public const string ClusterName = "cratis-stage";

    /// <summary>
    /// Hosts an Orleans silo with localhost clustering. Grain storage is in memory by default, or MongoDB when configured.
    /// Jobs, Chronicle-backed event-sourced state machines and workflows are registered.
    /// </summary>
    /// <param name="builder">The <see cref="WebApplicationBuilder"/> to configure.</param>
    /// <returns>The same <see cref="WebApplicationBuilder"/> for chaining.</returns>
    /// <remarks>
    /// The Chronicle kernel runs in the same container and is itself an Orleans silo on the Orleans default ports. The Stage silo
    /// therefore listens on its own ports, which <c language="text">Stage:Orleans:SiloPort</c> and <c language="text">Stage:Orleans:GatewayPort</c> can override.
    /// </remarks>
    public static WebApplicationBuilder AddStageOrleans(this WebApplicationBuilder builder) => builder.AddStageOrleans(null);

    /// <summary>
    /// Hosts the Stage silo using the published durable target when present, or the host's Orleans settings otherwise.
    /// </summary>
    /// <param name="builder">The <see cref="WebApplicationBuilder"/> to configure.</param>
    /// <param name="durable">The published MongoDB target, or <see langword="null"/> to use the host settings.</param>
    /// <returns>The same <see cref="WebApplicationBuilder"/> for chaining.</returns>
    internal static WebApplicationBuilder AddStageOrleans(this WebApplicationBuilder builder, PublishedGrainStorage? durable)
    {
        var siloPort = builder.Configuration.GetValue("Stage:Orleans:SiloPort", DefaultSiloPort);
        var gatewayPort = builder.Configuration.GetValue("Stage:Orleans:GatewayPort", DefaultGatewayPort);

        var local = CratisChoreographyOptions.Local();
        var invocations = builder.Configuration.GetSection(StageInvocationOptions.Section).Get<StageInvocationOptions>() ?? new();
        var storage = durable is not null ? GrainStorageMode.MongoDB : builder.Configuration.GetValue("Stage:Orleans:Storage", local.Storage);
        var connectionString = durable?.ConnectionString ?? builder.Configuration.GetValue("Stage:Orleans:ConnectionString", local.ConnectionString);
        var databaseName = durable?.DatabaseName ?? builder.Configuration.GetValue("Stage:Orleans:DatabaseName", local.DatabaseName);
        if (storage == GrainStorageMode.MongoDB)
        {
            AddMongoDBJobsStorage(builder.Services, connectionString, databaseName);
        }

        builder.AddCratisChoreography(new CratisChoreographyOptions
        {
            Clustering = local.Clustering,
            Storage = storage,
            ConnectionString = connectionString,
            DatabaseName = databaseName,
            ClusterId = ClusterName,
            ServiceId = ClusterName,
            Workflows = true,
            ConfigureWorkflows = options => SystemGates.Concurrency(invocations, options.CapabilityLimits)
        });

        // Applied after the localhost clustering the silo hosting registered, so these endpoints win. The development
        // membership's primary silo must be this silo, or it waits for a silo that is not there.
        builder.Services.Configure<EndpointOptions>(options =>
        {
            options.SiloPort = siloPort;
            options.GatewayPort = gatewayPort;
        });
        builder.Services.Configure<DevelopmentClusterMembershipOptions>(options =>
            options.PrimarySiloEndpoint = new IPEndPoint(IPAddress.Loopback, siloPort));

        builder.Services.AddEventSourcedStateMachines();
        builder.Services.AddEventSourcedWorkflows();

        // The engine instantiates every definition source and performer source it finds that is not registered, so wherever it is hosted the invocation
        // services must be registered too. They come after the lifecycles, which register their own before this, so abilities are found beside them.
        builder.Services.AddStageInvocations(builder.Configuration).ComposeWithAbilities().AddStageExtensions(builder.Configuration);
        builder.Services.PostConfigure<StageInvocationOptions>(options => options.GrainStorageIsDurable = storage == GrainStorageMode.MongoDB);
        return builder;
    }

    static void AddMongoDBJobsStorage(IServiceCollection services, string connectionString, string databaseName)
    {
        // Mirror AddCratisChoreographyMongoDBJobsStorage without its eager client: construction starts background connections.
        // Choreography's UseMongoDBClient uses TryAdd and its default IMongoClientFactory resolves this same singleton for grain storage.
        services.AddSingleton<IMongoClient>(_ => CreateMongoClient(connectionString));
        services.Configure<MongoDBJobsStorageOptions>(options => options.DatabaseNameResolver = (_, _) => databaseName);
        services.TryAddSingleton<ICustomSerializers, CustomSerializers>();
        services.TryAddSingleton<JobStateSerializer>();
        services.AddSingleton<IJobsStorage, MongoDBJobsStorage>();
        services.AddMongoDBWatcher();
    }

    static MongoClient CreateMongoClient(string connectionString)
    {
        try
        {
            return new MongoClient(MongoClientSettings.FromConnectionString(connectionString));
        }
        catch (Exception exception) when (exception is MongoConfigurationException or ArgumentException or FormatException or NotSupportedException)
        {
            // Driver configuration errors can quote the URI, so do not include the original exception.
            throw new InvalidOperationException("The MongoDB connection settings for Orleans grain storage are invalid.");
        }
    }
}
