// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Stage.Contracts.Rendering;

namespace Cratis.Stage.Rendering.Cratis.Scaffolding;

/// <summary>
/// Creates the deterministic in-memory inputs for a first-run Cratis backend application.
/// </summary>
public sealed partial class CratisBackendApplicationScaffold
{
    /// <summary>
    /// Creates the complete backend application scaffold without writing to a file system.
    /// </summary>
    /// <param name="request">The validated scaffold request.</param>
    /// <returns>Normalized UTF-8 text inputs in ordinal relative-path order.</returns>
    /// <exception cref="InvalidCratisBackendApplicationScaffold">Thrown when the request is missing.</exception>
    public ImmutableArray<ArtifactRenderInput> Create(CratisBackendApplicationScaffoldRequest request)
    {
        if (request is null)
        {
            throw new InvalidCratisBackendApplicationScaffold("A backend application scaffold requires a request.");
        }

        var profile = request.Profile;
        var artifacts = new List<(string RelativePath, string Content)>
        {
            (".editorconfig", EditorConfig()),
            ("Directory.Build.props", DirectoryBuildProps(profile)),
            ("Directory.Build.targets", DirectoryBuildTargets()),
            ("Directory.Packages.props", DirectoryPackagesProps(profile)),
            ($"{request.ProjectName}.csproj", Project(request)),
            ("README.md", Readme(request)),
            ($"{request.ProjectName}.slnx", Solution(request)),
            ("Program.cs", Program(request)),
            ("GeneratedAuthentication.cs", Authentication(request)),
            ("GeneratedAuthenticationPerimeter.cs", AuthenticationPerimeter(request)),
            ("GeneratedPolicyRegistration.cs", PolicyRegistration(request)),
            ("GeneratedProvideRegistration.cs", ProvideRegistration(request)),
            ("GeneratedAvailabilityRegistration.cs", AvailabilityRegistration(request)),
            ("GlobalUsings.cs", GlobalUsings()),
            ("appsettings.json", AppSettings(request)),
            ("docker-compose.yml", DockerCompose(profile))
        };
        if (request.RepositoryRoot)
        {
            artifacts.Add((CratisContinuousIntegration.WorkflowPath, CratisContinuousIntegration.Workflow(request)));
            artifacts.Add((CratisContinuousIntegration.DependabotPath, CratisContinuousIntegration.Dependabot()));
        }

        return
        [
            .. artifacts
                .OrderBy(artifact => artifact.RelativePath, StringComparer.Ordinal)
                .Select(artifact => Input(artifact.RelativePath, profile.Version, artifact.Content))
        ];
    }

    // The development image keeps its bundled MongoDB data in anonymous volumes, which a recreated container does not
    // get back: `docker compose down` followed by `up` would start from an empty store. Named volumes make the
    // lifecycle explicit - data survives restarts, recreation and regeneration, and only `down --volumes` removes it.
    internal static string DockerCompose(CratisBackendApplicationScaffoldProfile profile) =>
        $$"""
        services:
          chronicle:
            image: cratis/chronicle:{{profile.ChronicleImageVersion}}-development
            ports:
              - "27017:27017"
              - "35000:35000"
            volumes:
              - chronicle-data:/data/db
              - chronicle-config:/data/configdb
            healthcheck:
              # The development image uses a self-signed TLS certificate on localhost.
              test: ["CMD", "curl", "--fail", "--silent", "--show-error", "--insecure", "--http2", "https://localhost:35000/health"]
              interval: 5s
              timeout: 5s
              retries: 30
              start_period: 10s

        volumes:
          chronicle-data:
          chronicle-config:
        """;

    static ArtifactRenderInput Input(string relativePath, string version, string content)
    {
        var withSingleTrailingLineFeed = $"{content.TrimEnd('\r', '\n')}\n";
        return CratisArtifactRenderInput.CreateText(relativePath, version, withSingleTrailingLineFeed);
    }

    static string Program(CratisBackendApplicationScaffoldRequest request) =>
        $$"""
        using Cratis.Arc.MongoDB;
        using Cratis.Choreography.Chronicle.Hosting;
        using Cratis.Choreography.Hosting;
        using Cratis.Chronicle;
        using Cratis.Chronicle.Diagnostics;

        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddHealthChecks();
        builder.Services.AddSingleton<Action<ChronicleTelemetryOptions>>(telemetry => telemetry.EventSourceIdTracing = EventSourceIdTracing.Omitted);

        // Register first to preserve availability options and scoped request context (Cratis/Arc#3975).
        {{request.RootNamespace}}.GeneratedAvailability.Registration.Register(builder);

        // Opt in with Raw, or Hashed with an EventSourceIdHashKey of at least 32 characters from a secret store.
        builder.AddCratis(
            configureArcBuilder: arc => arc.WithMongoDB(),
            configureChronicleBuilder: chronicle => chronicle.WithCamelCaseNamingPolicy()
                .WithTelemetry(telemetry => telemetry.EventSourceIdTracing = EventSourceIdTracing.Omitted));

        // The Orleans silo that runs jobs, event-sourced state machines and workflows. The local configuration is localhost
        // clustering with in-memory grain storage: it starts with the application and needs no extra service, but jobs and
        // workflow runs do not survive a restart. Configure durable storage here when they must.
        builder.AddCratisChoreography(new CratisChoreographyOptions
        {
            Clustering = ClusteringMode.Localhost,
            Storage = GrainStorageMode.InMemory,
            Workflows = true
        });
        builder.Services.AddEventSourcedStateMachines();
        builder.Services.AddEventSourcedWorkflows();
        {{request.RootNamespace}}.GeneratedPolicies.Registration.Register(builder.Services);
        {{request.RootNamespace}}.GeneratedProvides.Registration.Register(builder.Services);
        {{request.RootNamespace}}.GeneratedAuthentication.Authentication.Add(builder);
        ConfigureServices(builder);
        RegisterCommandCalendars(builder.Services);

        var app = builder.Build();
        {{request.RootNamespace}}.GeneratedAuthentication.Authentication.Use(app);
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.UseCratis();
        app.MapHealthChecks("{{HealthRoute}}");
        app.MapFallbackToFile("/index.html");
        ConfigureApplication(app);

        await app.RunAsync();

        // Optional partial methods disappear when no implementation is supplied.
        public partial class Program
        {
            static partial void RegisterCommandCalendars(IServiceCollection services);
            static partial void ConfigureServices(WebApplicationBuilder builder);
            static partial void ConfigureApplication(WebApplication app);
        }
        """;

    static string PolicyRegistration(CratisBackendApplicationScaffoldRequest request) =>
        $$"""
        using Microsoft.Extensions.DependencyInjection;

        namespace {{request.RootNamespace}}.GeneratedPolicies;

        /// <summary>
        /// Registers the policies generated from the Screenplay application.
        /// </summary>
        public static partial class Registration
        {
            /// <summary>
            /// Registers generated policies when the application contains protected operations.
            /// </summary>
            /// <param name="services">The application's services.</param>
            public static void Register(IServiceCollection services) => RegisterGenerated(services);

            static partial void RegisterGenerated(IServiceCollection services);
        }
        """;

    static string ProvideRegistration(CratisBackendApplicationScaffoldRequest request) =>
        $$"""
        using Microsoft.Extensions.DependencyInjection;

        namespace {{request.RootNamespace}}.GeneratedProvides;

        /// <summary>
        /// Registers the values the Screenplay application provides to its request context.
        /// </summary>
        public static partial class Registration
        {
            /// <summary>
            /// Registers the provided value resolvers when the model provides values.
            /// </summary>
            /// <param name="services">The application's services.</param>
            public static void Register(IServiceCollection services) => RegisterGenerated(services);

            static partial void RegisterGenerated(IServiceCollection services);
        }
        """;

    static string AvailabilityRegistration(CratisBackendApplicationScaffoldRequest request) =>
        $$"""
        using Microsoft.Extensions.Hosting;

        namespace {{request.RootNamespace}}.GeneratedAvailability;

        /// <summary>
        /// Registers the audiences, availability blocks and gates of the Screenplay application.
        /// </summary>
        public static partial class Registration
        {
            /// <summary>
            /// Registers the availability engine, its gates and the audience source when the model uses availability.
            /// </summary>
            /// <param name="builder">The application's builder.</param>
            public static void Register(IHostApplicationBuilder builder) => RegisterGenerated(builder);

            static partial void RegisterGenerated(IHostApplicationBuilder builder);
        }
        """;

    static string AppSettings(CratisBackendApplicationScaffoldRequest request) =>
        $$"""
        {
          "Cratis": {
            "Arc": {
              "GeneratedApis": {
                "RoutePrefix": "{{GeneratedApiRoutes.RoutePrefix}}",
                "IncludeCommandNameInRoute": false,
                "SegmentsToSkipForRoute": {{GeneratedApiRoutes.SegmentsToSkipForRoute}}
              }
            },
            "Chronicle": {
              "EventStore": "{{request.ApplicationName}}",
              "ConnectionString": "chronicle://chronicle-dev-client:chronicle-dev-secret@localhost:35000"
            },
            "MongoDB": {
              "Server": "mongodb://localhost:27017",
              "Database": "{{request.ApplicationName}}"
            }
          }
        }
        """;
}
