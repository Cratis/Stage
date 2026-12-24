// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Arc.Commands;
using Cratis.Chronicle;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Extensions;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Api;
using Cratis.Stage.Contracts;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Host.Extensions;
using Cratis.Stage.Host.Extensions.Activation;
using Cratis.Stage.Host.Extensions.Components;
using Cratis.Stage.Host.Extensions.Inbound;
using Cratis.Stage.Host.Extensions.Packages;
using Cratis.Stage.Host.Invocations;
using Cratis.Stage.Host.Lifecycles;
using Cratis.Stage.Host.Published;
using Cratis.Stage.Host.Workbench;
using Cratis.Stage.Lifecycles;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;
using ScenePackage = Cratis.Scene.Model.Packages.ScenePackage;

namespace Cratis.Stage.Host;

internal static class SemanticHost
{
    internal static async Task Run(string[] args, string modelPath, PublishedPackage? package = null, PublishedOptions? published = null, StageHostMode? hostMode = null)
    {
        var (app, initialize) = await Build(args, modelPath, package, published, hostMode);
        if (initialize is null)
        {
            await app.RunAsync();
            return;
        }

        await app.StartAsync();
        await initialize();
        await app.WaitForShutdownAsync();
    }

    internal static async Task<(WebApplication App, Func<Task>? Initialize)> Build(string[] args, string modelPath, PublishedPackage? package = null, PublishedOptions? published = null, StageHostMode? hostMode = null)
    {
        var issues = new List<StageUnsupportedIssue>();
        var notes = new List<SemanticModelLoadDiagnostic>();

        var eventStore = published is null ? ContainerEventStoreName.Resolve() : published.EventStoreFor(package!.Manifest.PublishedName);
        SemanticRebuiltWorld? rebuilt = null;
        var builder = WebApplication.CreateBuilder(StageHostModeSelection.ConfigurationArguments(args));
        builder.Configuration.AddJsonFile(
            Environment.GetEnvironmentVariable("STAGE_CONFIG") is { Length: > 0 } configuredPath
                ? configuredPath
                : Path.Combine(builder.Environment.ContentRootPath, "cratis-stage.json"),
            optional: true,
            reloadOnChange: true);
        var mode = hostMode ?? StageHostModeSelection.Read(builder.Configuration, args, StageRuntimeEngine.Semantic);
        var packages = await LoadExtensionPackages(modelPath, builder.Configuration, issues);
        ExtensionPackageHosting.UseContracts(modelPath, packages);

        // A package that is refused stops the model being loaded at all: nothing it names may be compiled against, let alone run.
        var strings = new StageStrings(modelPath);
        var (loaded, scene) = packages.Refusals.Count > 0 ? (null, null) : await LoadModel(modelPath, issues, notes, package?.Manifest.ApplicationName, strings);
        var authentication = mode == StageHostMode.Published ? published ?? PublishedOptions.From(builder.Configuration) : null;
        authentication?.EnsureComplete();
        var grainStorage = authentication?.GrainStorageFor(eventStore);
        var development = SandboxActingUserAccess.Configure(builder, mode);
        var routeOptions = StageHttpRouteOptions.FromConfiguration(builder.Configuration);
        var bodySettings = SemanticBodyWorkerOptions.From(builder.Configuration);
        var bodies = loaded is null ? null : await SemanticBodyWorkerHosting.Start(loaded, modelPath, bodySettings, notes);
        var admission = CreateAdmission(loaded, bodies, issues);
        var refusals = DescribeRefusals(loaded, admission, scene, StagePackageEndpoints.Read(builder.Configuration)?.Set.Catalog);
        var surface = loaded is not null && issues.Count == 0 ? StageHttpSurface.Create(loaded.Model, routeOptions) : null;
        builder.AddStageCratis(eventStore, $"Cratis Stage ({eventStore})", routeOptions, authentication);
        if (surface is not null)
        {
            StageLifecycleHosting.Add(builder.Services, loaded!.Plan, bodies);
        }

        builder.AddStageOrleans(grainStorage);
        if (mode == StageHostMode.Sandbox && SandboxUsersOptions.Read(builder.Configuration, development).Enabled)
        {
            builder.Services.Replace(ServiceDescriptor.Singleton(provider => SandboxUsers.Load(modelPath, provider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SandboxUsers).FullName!))));
        }

        builder.Services.AddSingleton(new StageEventStoreName(eventStore));
        if (packages.Loaded.Count > 0)
        {
            var modelPackages = new ExtensionPackages(packages, SystemExtensionReferences.Read(modelPath));
            if (loaded is not null && ExtensionUiContracts.Read(modelPath, loaded.Model) is { } uiContract)
            {
                // What the extension hosting answers from is what the model names and the locked packages describe, not an empty seam.
                var placed = ExtensionModelHosting.Add(builder.Services, loaded.Model.Application, uiContract, modelPackages);
                scene = scene is null ? null : ExtensionSceneComponents.Apply(scene, placed, modelPackages);
            }

            PinnedAbilityCatalog.AddExtensionPackages(builder.Services, modelPackages);
            var overrides = new ModelActivationOverrides(SystemActivationOverrides.Read(modelPath));
            builder.Services.Replace(ServiceDescriptor.Singleton(provider => new ActivatedSystems(modelPackages, overrides, provider.GetRequiredService<IOptions<ExtensionOptions>>())));
        }
        if (surface is not null)
        {
            builder.Services.AddSingleton(SemanticCalendarOptions.FromConfiguration(builder.Configuration));
            SemanticRuntimeHosting.Add(builder.Services, loaded!.Plan, RebuiltWorldProvider(() => rebuilt), bodies);
            builder.Services.AddSingleton(bodySettings);
            builder.Services.AddSingleton<SemanticFactReader>();
            builder.Services.AddSingleton<ISemanticFactReader>(provider => provider.GetRequiredService<SemanticFactReader>());
            builder.Services.AddSingleton<ISemanticPersonalFactReader>(provider => provider.GetRequiredService<SemanticFactReader>());
            builder.Services.AddSingleton<DynamicTypeFactory>();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddControllers();
            if (mode == StageHostMode.Sandbox)
            {
                builder.Services.AddSingleton<ISpecificationRunProcess, SpecificationRunProcess>();
                builder.Services.AddSingleton(SemanticSpecificationProcessOptions.FromConfiguration(builder.Configuration));
                builder.Services.AddSingleton(StageJourneyOptions.FromConfiguration(builder.Configuration));
                builder.Services.AddSingleton(_ => new StageJourneyClient());
            }
            AddSandboxServices(builder.Services, mode);
        }

        var sandboxNotes = mode == StageHostMode.Sandbox ? SandboxNotes.Read(builder.Configuration) : null;
        var extensions = sandboxNotes is { Enabled: true }
            ? PublishedHostExtensions.Select(PublishedHostExtensions.Registered, true)
            : SelectExtensions(published, package);
        if (loaded is not null && extensions.Any(extension => extension.Name == PublishedHostExtensions.Notes))
        {
            HostExtensionEvents.EnsureDistinct(loaded.Plan);
        }

        var hostContext = published is null ? new PublishedHostContext(builder, null, null, eventStore) : new PublishedHostContext(builder, published, package!.Manifest, eventStore);
        foreach (var extension in extensions)
        {
            extension.ConfigureServices(hostContext);
        }

        // Arc discovers every referenced assembly, so Notes' routes would otherwise exist unconfigured wherever Notes is not enabled.
        if (extensions.All(extension => extension.Name != PublishedHostExtensions.Notes))
        {
            builder.Services.ExcludeFromArc(NotesChronicleArtifacts.Assemblies);
        }

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedHost | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedPrefix;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            foreach (var network in authentication?.Networks() ?? [])
            {
                options.KnownIPNetworks.Add(new System.Net.IPNetwork(network.Prefix, network.Length));
            }
        });
        if (authentication is { UsesOidc: true, TrustedProxies.Count: 0 })
        {
            // ASPNETCORE_FORWARDEDHEADERS_ENABLED can install middleware even when Stage does not.
            builder.Services.PostConfigure<ForwardedHeadersOptions>(options => options.ForwardedHeaders = ForwardedHeaders.None);
        }

        var app = builder.Build();
        if (authentication is { FallsBackToInMemoryGrains: true })
        {
            StageLog.SiloGrainStorageFellBackToMemory(app.Logger);
        }

        if (mode == StageHostMode.Published)
        {
            // Before anything can serve or authenticate: tooling paths answer 404.
            app.UseToolingRefusal();
            if (authentication!.UsesTrustedProxy)
            {
                app.UseTrustedProxyPrincipalGuard(authentication.Networks());
            }
        }

        if (authentication?.UsesOidc == true)
        {
            if (authentication.TrustedProxies.Count > 0)
            {
                app.UseForwardedHeaders();
            }
            PublishedAuthentication.Use(app, authentication);
        }
        else
        {
            app.UseSandboxIdentityHeaders();
            app.UseForwardedHeaders();
            app.UseSandboxAuthentication();
        }
        app.UseDefaultFiles();
        app.UseStaticFiles(StageStaticFileOptions.Create());
        if (mode == StageHostMode.Sandbox)
        {
            StageModelAssets.Use(app, modelPath);
        }

        app.UseRouting();
        if (authentication?.UsesOidc == true)
        {
            app.UseAuthorization();
        }
        app.UseCratisChronicle();
        StagePackageEndpoints.Map(app);
        if (packages.Loaded.Count > 0)
        {
            ExtensionPackageEndpoints.MapAssets(app, packages);
            if (mode == StageHostMode.Sandbox && ExtensionsEnabled(app)) ExtensionActivationEndpoints.MapScreens(app);
        }

        if (mode == StageHostMode.Sandbox)
        {
            SandboxActingUser.Map(app);
            ExtensionPackageEndpoints.MapTooling(app, packages);
            if (ExtensionsEnabled(app)) ExtensionActivationEndpoints.MapTooling(app);
            app.MapPost("/stage/load", () => Results.Conflict());
            var entries = SemanticAdmissionLocations.Describe(admission, bodies, loaded);
            app.MapGet("/stage/semantic/admission", () => Results.Json(new { engine = "semantic", issues = issues.Select(issue => issue.Details), refusedSpecifications = DescribeRefusedSpecifications(loaded), entries }, StageJson.Options));
            MapReadModelBrowserPage(app);
        }
        LogRenderedAround(app, admission);
        MapSceneIfLoaded(app, scene, loaded?.Model, strings);

        if (surface is null && published is not null)
        {
            throw new PublishedModeRefused([.. issues.Select(issue => $"{issue.Capability} {issue.Artifact}: {issue.Details}").DefaultIfEmpty("The model could not be loaded.")]);
        }

        if (surface is null)
        {
            MapStatus(app, () => new StageStatus("unsupported", null, null) { Engine = "semantic", Issues = issues }, notes, refusals);
            MapRefusedHostRoutes(app, issues, mode);
            if (mode == StageHostMode.Published)
            {
                PublishedSurface.EnsureNoTooling(app);
            }
            return (app, null);
        }

        LifecycleDriver? lifecycles = null;
        var modelName = loaded!.Model.Application.Modules.FirstOrDefault()?.Name ?? "EventModel";
        MapStatus(app, () => RegistrationStatus(rebuilt?.World, issues, app.Services, modelName, modelPath), notes, refusals);
        if (mode == StageHostMode.Sandbox)
        {
            SemanticSpecificationRuns.Map(app, loaded.Plan, modelPath, loaded);
            var journeyRoutes = scene is null ? null : new StageRoutesSource(new StageSceneRoutes(scene, app.Services, app.Logger), loaded.Model);
            StageJourneyReplay.Map(app, () => journeyRoutes?.Build(), () => RegistrationStatus(rebuilt?.World, issues, app.Services, modelName, modelPath));
            StageLifecycleEndpoints.Map(app, loaded.Plan, () => lifecycles, bodies);
            InvocationEndpoints.Map(app);
            if (app.Services.GetService<IInboundDeliveries>() is not null) InboundDeliveryEndpoints.Map(app);
            SemanticReadModelBrowser.Map(app, new(app.Services.GetRequiredService<ISemanticRuntime>(), () => rebuilt is not null, context => issues.Count > 0 ? RefusedResponse(context, issues) : null, admission));
            SemanticGraphBrowser.Map(app, app.Services.GetRequiredService<ISemanticRuntime>(), () => rebuilt is not null, context => issues.Count > 0 ? RefusedResponse(context, issues) : null);
            if (sandboxNotes is { Enabled: true })
            {
                ModelReferencesEndpoint.Map(app, sandboxNotes.Document(builder.Configuration, loaded.Model, scene));
            }
        }
        else if (published is not null)
        {
            ModelReferencesEndpoint.Map(app, package!.Manifest, PublishedHostExtensions.NotesEnabled(published, package.Manifest));
        }

        UseReadinessGate(app, () => rebuilt?.World, issues);
        app.Use((context, next) => SemanticUnsupportedResponses.Rewrite(context, () => next(context)));
        app.UseWebSockets();
        app.MapControllers();
        StageEndpointMapper.Map(app, surface);
        if (mode == StageHostMode.Sandbox)
        {
            app.UseSandboxIdentity(modelPath, loaded.Model, surface);
        }

        app.UseCratisArc();
        if (mode == StageHostMode.Sandbox)
        {
            app.MapOpenApi();
            app.MapScalarApiReference(options => options.WithDynamicBaseServerUrl());
            app.MapWorkbenchProxy(WorkbenchAddress.For(app.Services));
        }

        foreach (var extension in extensions)
        {
            extension.MapEndpoints(app, hostContext);
        }

        app.MapFallbackToFile("index.html");
        if (mode == StageHostMode.Published)
        {
            PublishedSurface.EnsureNoTooling(app);
        }

        return (app, Initialize);

        async Task Initialize()
        {
            try
            {
                var seeds = SemanticSeeds.Read(modelPath, loaded.Plan, bodies);
                foreach (var diagnostic in seeds.Diagnostics)
                {
                    StageLog.SeedLeftOut(app.Logger, diagnostic.Code, diagnostic.Message, diagnostic.Source);
                }

                notes.AddRange(seeds.Diagnostics);
                var seedLogger = app.Services.GetRequiredService<ILogger<SemanticFactAppender>>();
                rebuilt = await SemanticChronicleRegistration.RegisterAndRebuild(app.Services.GetRequiredService<IChronicleClient>(), eventStore, new SemanticReplayPlan(loaded.Plan, bodies), seeds, loaded.Realization.Sinks.Graphs, notes, seedLogger);
                await SemanticInbox.Start(app.Services.GetRequiredService<IChronicleClient>(), eventStore, loaded.Plan, (ISemanticForeignFacts)app.Services.GetRequiredService<ISemanticRuntime>());
                lifecycles = await StageLifecycleHosting.Start(app.Services, loaded.Plan, bodies);
            }
            catch (SemanticWorldRebuildRefused exception)
            {
                issues.Add(new StageUnsupportedIssue("World", "model", $"World rebuild refused: {exception.Message}"));
            }
            catch (Exception exception)
            {
                issues.Add(new StageUnsupportedIssue("World", "model", $"Chronicle initialization failed: {exception.Message}"));
            }
        }
    }

    internal static void AddSandboxServices(IServiceCollection services, StageHostMode mode)
    {
        if (mode != StageHostMode.Sandbox) return;
        services.AddWorkbenchProxy();
        services.AddOpenApi(options => options.AddDocumentTransformer<StageOnlyOperationsDocumentTransformer>());
    }

    internal static void LogRenderedAround(WebApplication app, SemanticRuntimeAdmission? admission)
    {
        foreach (var entry in admission?.Entries.Where(entry => entry.Status == "renderedAround") ?? [])
        {
            StageLog.RenderedAround(app.Logger, entry.Kind, entry.Artifact, entry.Details!);
        }
    }

    internal static async Task<(LoadedSemanticModel? Model, SceneApplication? Scene)> LoadModel(string modelPath, List<StageUnsupportedIssue> issues, List<SemanticModelLoadDiagnostic>? notes = null, string? applicationName = null, StageStrings? strings = null)
    {
        var found = new List<StageLoadIssue>();
        var (model, scene) = await StageModelLoader.LoadForRunningModel(modelPath, found, notes, applicationName);
        issues.AddRange(found.Select(issue => new StageUnsupportedIssue(issue.Capability, issue.Artifact, issue.Details)));

        if (!(strings ?? new StageStrings(modelPath)).Admit(model?.LocaleSource?.Application, issues)) return (null, null);
        if (notes is not null && model is not null && scene is not null)
        {
            var slices = SemanticModelWalker.Slices(model.Model).Select(located => located.Slice).ToArray();
            var document = JsonSerializer.SerializeToElement(scene, StageSceneJson.Options);
            notes.AddRange(UnpopulatedItemForms.In(document, slices.SelectMany(slice => slice.ReadModels), slices.SelectMany(slice => slice.Queries), property => property.Name)
                .Select(message => new SemanticModelLoadDiagnostic(UnpopulatedItemForms.DiagnosticCode, message) { Severity = DiagnosticSeverity.Warning }));
            notes.AddRange(UnpopulatedItemForms.MissingInputsIn(document, slices.SelectMany(slice => slice.Commands), CommandSceneKeys.For(model.Model.Application), property => property.Name)
                .Select(message => new SemanticModelLoadDiagnostic(UnpopulatedItemForms.MissingInputDiagnosticCode, message) { Severity = DiagnosticSeverity.Warning }));
        }

        return (model, scene);
    }

    // Endpoint routing ignores trailing slashes. Match the exact path so the canonical URL never redirects to itself.
    internal static void MapReadModelBrowserPage(IApplicationBuilder app) => app.MapWhen(
        context => HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/read-models/",
        branch => branch.Run(context => Results.Redirect($"../read-models{context.Request.QueryString}").ExecuteAsync(context)));

    internal static void MapSceneIfLoaded(WebApplication app, SceneApplication? scene, ExecutableSemanticModel? model, StageStrings strings)
    {
        if (scene is null || model is null) return;
        MapSceneEndpoints(app, scene, model, strings);
    }

    internal static void MapSceneEndpoints(WebApplication app, SceneApplication scene, string modelPath, ExecutableSemanticModel model) =>
        MapSceneEndpoints(app, scene, model, new StageStrings(modelPath));

    internal static void UseReadinessGate(IApplicationBuilder app, Func<SemanticWorld?> world, List<StageUnsupportedIssue> issues) => app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments("/api") && (world() is null || issues.Count > 0))
        {
            if (issues.Count > 0)
            {
                var issue = issues[0];
                context.Response.Headers["Stage-Unsupported-Capability"] = issue.Capability;
                context.Response.Headers["Stage-Unsupported-Artifact"] = issue.Artifact;
                await Results.Json(new CommandResult { ExceptionMessages = issues.Select(entry => $"Unsupported({entry.Capability}) {entry.Artifact}: {entry.Details}") }, statusCode: StatusCodes.Status501NotImplemented).ExecuteAsync(context);
            }
            else
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            }

            return;
        }

        await next(context);
    });

    internal static Func<SemanticWorld> WorldProvider(Func<SemanticWorld?> world) =>
        () => world() ?? throw new SemanticWorldRebuildRefused("The semantic world has not been reconstructed yet.");

    internal static Func<SemanticRebuiltWorld> RebuiltWorldProvider(Func<SemanticRebuiltWorld?> rebuilt) =>
        () => rebuilt() ?? throw new SemanticWorldRebuildRefused("The semantic world has not been reconstructed yet.");

    /// <summary>
    /// Describes the specifications left out of the running model, with the diagnostics that refused each, for the admission report.
    /// </summary>
    /// <param name="loaded">The loaded model, or null when none was admitted.</param>
    /// <returns>One entry per refused specification.</returns>
    internal static object[] DescribeRefusedSpecifications(LoadedSemanticModel? loaded) =>
        [.. (loaded?.RefusedSpecifications ?? []).Select(specification => new
        {
            id = specification.Id,
            name = specification.Origin?.Effective.Name,
            diagnostics = specification.Diagnostics.Select(diagnostic => new { code = diagnostic.Code, message = diagnostic.Message })
        })];

    internal static IReadOnlyList<StageRefusal>? DescribeRefusals(LoadedSemanticModel? loaded, SemanticRuntimeAdmission? admission, SceneApplication? scene = null, IEnumerable<ScenePackage>? approvedPackages = null)
    {
        if (loaded is null || admission is null) return null;

        var blocking = admission.Blocking.ToHashSet();
        var refusals = admission.Entries
            .Where(entry => entry.Status == "unsupported" && !blocking.Contains(entry))
            .Select(entry => new StageRefusal(entry.Kind, entry.Artifact, entry.Capability!, entry.Details!)
            {
                Name = RefusalName(loaded.Plan, entry)
            })
            .Concat(loaded.RefusedSpecifications.Select(specification => new StageRefusal(
                "specification",
                specification.Id.ToString(),
                "Specification",
                string.Join(' ', specification.Diagnostics.Select(diagnostic => $"{diagnostic.Code}: {diagnostic.Message}")))
            {
                Name = specification.Origin?.Effective.Name
            }))
            .Concat(UndrawnLayoutRefusals(scene, approvedPackages))
            .ToArray();
        return refusals.Length == 0 ? null : refusals;
    }

    internal static StageStatus RegistrationStatus(SemanticWorld? world, List<StageUnsupportedIssue> issues, IServiceProvider services, string modelName, string modelPath)
    {
        if (issues.Count > 0)
        {
            return new StageStatus("unsupported", null, WarmStageHandoff.ReadHandoffId(modelPath)) { Engine = "semantic", Issues = issues };
        }

        return world is null
            ? new StageStatus("loading", null, WarmStageHandoff.ReadHandoffId(modelPath)) { Engine = "semantic" }
            : Status(services.GetRequiredService<ISemanticRuntime>(), modelName, modelPath);
    }

    internal static StageStatus Status(ISemanticRuntime runtime, string modelName, string modelPath) => runtime is ISemanticRuntimeStatus { FaultReason: { } reason }
        ? new StageStatus("unsupported", null, WarmStageHandoff.ReadHandoffId(modelPath))
        {
            Engine = "semantic",
            Issues = [new StageUnsupportedIssue("World", "model", reason)]
        }
        : new StageStatus("ready", new StageStatusModel(modelName), WarmStageHandoff.ReadHandoffId(modelPath)) { Engine = "semantic" };

    internal static void MapStatus(WebApplication app, Func<StageStatus> status, IReadOnlyList<SemanticModelLoadDiagnostic>? notes = null, IReadOnlyList<StageRefusal>? refusals = null) =>
        app.MapGet("/stage/status", async (int? wait, CancellationToken aborted) => (await StageStatusWait.Until(status, wait, Task.Delay, aborted)) with
        {
            Notes = notes is { Count: > 0 } ? notes : null,
            Refusals = refusals
        });

    internal static void MapRefused(WebApplication app, List<StageUnsupportedIssue> issues, string engine = "semantic", IReadOnlyList<SemanticModelLoadDiagnostic>? notes = null)
    {
        MapStatus(app, () => new StageStatus("unsupported", null, null) { Engine = engine, Issues = issues }, notes);
        MapSandboxRefusedRoutes(app, issues, engine);
    }

    internal static IResult RefusedResponse(HttpContext context, List<StageUnsupportedIssue> issues)
    {
        var issue = issues[0];
        context.Response.Headers["Stage-Unsupported-Capability"] = issue.Capability;
        context.Response.Headers["Stage-Unsupported-Artifact"] = issue.Artifact;

        return Results.Json(new CommandResult { ExceptionMessages = issues.Select(entry => $"Unsupported({entry.Capability}) {entry.Artifact}: {entry.Details}") }, statusCode: StatusCodes.Status501NotImplemented);
    }

    static void MapRefusedHostRoutes(WebApplication app, List<StageUnsupportedIssue> issues, StageHostMode mode)
    {
        if (mode == StageHostMode.Sandbox)
        {
            MapSandboxRefusedRoutes(app, issues, "semantic");
            return;
        }

        MapRefusedApi(app, issues);
        app.MapFallbackToFile("index.html");
    }

    static void MapSandboxRefusedRoutes(WebApplication app, List<StageUnsupportedIssue> issues, string engine)
    {
        app.MapPost(SemanticSpecificationRuns.Route, (HttpContext context) => RefusedResponse(context, issues));
        StageJourneyReplay.MapRefused(app, issues);
        if (engine == "semantic")
        {
            app.MapGet(SemanticReadModelBrowser.Route, (HttpContext context) => RefusedResponse(context, issues));
            app.MapGet($"{SemanticReadModelBrowser.Route}/{{id}}", (HttpContext context, string id) => RefusedResponse(context, issues));
            app.MapGet($"{SemanticGraphBrowser.Route}/{{name}}", (HttpContext context, string name) => RefusedResponse(context, issues));
            app.MapFallbackToFile("/read-models", "index.html");
        }
        MapRefusedApi(app, issues);
    }

    static string? RefusalName(SemanticExecutionPlan plan, SemanticAdmissionEntry entry) =>
        SemanticId.TryParse(entry.Artifact, out var id) ? entry.Kind switch
        {
            "command" => plan.Commands.GetValueOrDefault(id)?.Name,
            "event" => plan.Events.GetValueOrDefault(id)?.Name,
            "projection" => plan.Projections.GetValueOrDefault(id)?.Name,
            "readModel" => plan.ReadModels.GetValueOrDefault(id)?.Name,
            "query" => plan.Queries.GetValueOrDefault(id)?.Name ?? plan.Model.Application.GraphQueries.FirstOrDefault(query => query.Id == id)?.Name,
            "reaction" => plan.Reactions.FirstOrDefault(reaction => reaction.Id == id)?.Name,
            "specification" => plan.Specifications.GetValueOrDefault(id)?.Name,
            _ => null
        } : null;

    // A layout the frontend's fallback cannot draw in full hides screens in it, while the model itself still runs.
    static IEnumerable<StageRefusal> UndrawnLayoutRefusals(SceneApplication? scene, IEnumerable<ScenePackage>? approvedPackages) => scene is null
        ? []
        : UndrawnLayouts.In(System.Text.Json.JsonSerializer.SerializeToElement(scene, StageSceneJson.Options), approvedPackages)
            .Select(layout => new StageRefusal("layout", layout.Name, "Layout", $"{UndrawnLayouts.DiagnosticCode}: {layout.Message}") { Name = layout.Name });

    static void MapSceneEndpoints(WebApplication app, SceneApplication scene, ExecutableSemanticModel model, StageStrings strings)
    {
        var routes = new StageSceneRoutes(scene, app.Services, app.Logger);
        var stageRoutes = new StageRoutesSource(routes, model);

        // The EventModel visitor names the application after its first modeled module (or EventModel
        // when none is declared), rather than after the source folder used by the semantic compiler.

        // Serialized as its runtime type, so that what Stage carries beside the Scene model reaches the runtime.
        app.MapGet("/stage/scene", () => Results.Json<object>(routes.Scene.ForRuntime(), StageSceneJson.Options));
        app.MapGet("/stage/routes", () => Results.Json(stageRoutes.Build(), StageJson.Options));
        app.MapGet("/stage/locales", () => Results.Json(strings.Locales(), StageJson.Options));
        app.MapGet("/stage/strings/{locale}", (string locale) => Results.Json(strings.Dictionary(locale), StageJson.Options));
    }

    static bool ExtensionsEnabled(WebApplication app) => app.Services.GetRequiredService<IOptions<ExtensionOptions>>().Value.Enabled;

    static IReadOnlyList<IPublishedHostExtension> SelectExtensions(PublishedOptions? published, PublishedPackage? package) => published is null
        ? []
        : PublishedHostExtensions.Select(PublishedHostExtensions.Registered, PublishedHostExtensions.NotesEnabled(published, package!.Manifest));

    static async Task<ExtensionPackageSet> LoadExtensionPackages(string modelPath, ConfigurationManager configuration, List<StageUnsupportedIssue> issues)
    {
        using var loggers = LoggerFactory.Create(logging => logging.AddConfiguration(configuration.GetSection("Logging")).AddConsole());
        var packages = await ExtensionPackageHosting.Load(modelPath, configuration, loggers);
        issues.AddRange(packages.Refusals.Select(refusal => refusal.ToIssue()));

        return packages;
    }

    static SemanticRuntimeAdmission? CreateAdmission(LoadedSemanticModel? loaded, SemanticBodyExecution? bodies, List<StageUnsupportedIssue> issues)
    {
        if (loaded is null) return null;
        var admission = new SemanticRuntimeAdmission(loaded.Plan, id => loaded.ImplementationRequirements.FirstOrDefault(requirement => requirement.RequirementId == id)?.Member, bodies);
        issues.AddRange(admission.Blocking.Select(entry => new StageUnsupportedIssue(entry.Capability!, entry.Artifact, entry.Details!)));
        return admission;
    }

    static void MapRefusedApi(WebApplication app, List<StageUnsupportedIssue> issues)
    {
        app.MapMethods("/api/{**path}", ["GET", "POST", "PUT", "DELETE", "PATCH", "QUERY"], (HttpContext context, string path) => RefusedResponse(context, issues))
            .ExcludeFromDescription();
    }
}
