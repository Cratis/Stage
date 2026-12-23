// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Chronicle;
using Cratis.Chronicle.EventSequences;
using Cratis.Stage;
using Cratis.Stage.Api;
using Cratis.Stage.Contracts;
using Cratis.Stage.Host;
using Cratis.Stage.Host.Export;
using Cratis.Stage.Host.Extensions;
using Cratis.Stage.Host.Extensions.Components;
using Cratis.Stage.Host.Published;
using Cratis.Stage.Host.Workbench;
using Cratis.Stage.Runtime;
using Microsoft.AspNetCore.HttpOverrides;
using Scalar.AspNetCore;

using StageHostMode = Cratis.Stage.Host.StageHostMode;
using StageHostModeSelection = Cratis.Stage.Host.StageHostModeSelection;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

if (args.Length > 0 && args[0] == "export")
{
    Environment.Exit(await StageExportCommand.Run(args[1..], Console.Out, Console.Error));
    return;
}

var engine = StageRuntimeEngineSelection.Read(args);
var earlyConfiguration = StageHostModeSelection.EarlyConfiguration(args);
StageHostMode hostMode;
try
{
    hostMode = StageHostModeSelection.Read(args, earlyConfiguration);
}
catch (StageHostModeRefused refused)
{
    await Console.Error.WriteLineAsync(refused.Message);
    Environment.Exit(78);
    return;
}

if (hostMode == StageHostMode.Published)
{
    try
    {
        if (args.Contains("--warm", StringComparer.Ordinal) || (bool.TryParse(Environment.GetEnvironmentVariable("STAGE_WARM"), out var warmRequested) && warmRequested))
        {
            throw new PublishedModeRefused(["Warm mode is not available in published mode; a published host starts from its package."]);
        }

        if (engine != StageRuntimeEngine.Semantic)
        {
            throw new PublishedModeRefused(["Published mode runs the semantic engine only."]);
        }

        _ = StageHostModeSelection.Read(earlyConfiguration, args, engine);
        var publishedOptions = PublishedOptions.From(earlyConfiguration);
        publishedOptions.EnsureComplete();
        var package = PublishedPackage.Read(publishedOptions.PackagePath);
        await SemanticHost.Run(args, package.ModelPath, package, publishedOptions, hostMode);
    }
    catch (Exception refused) when (refused is PublishedModeRefused or StageHostModeRefused)
    {
        await Console.Error.WriteLineAsync(refused.Message);
        Environment.Exit(78);
    }

    return;
}

var modelPath = args.FirstOrDefault(argument => !argument.StartsWith('-'));
var warmMode = args.Contains("--warm", StringComparer.Ordinal) ||
               (modelPath is null && bool.TryParse(Environment.GetEnvironmentVariable("STAGE_WARM"), out var warm) && warm);

if (!warmMode && modelPath is null)
{
    throw new MissingModelArgument();
}

if (warmMode)
{
    await WarmHost.Run(args, engine);
    return;
}

if (engine == StageRuntimeEngine.Semantic)
{
    await SemanticHost.Run(args, modelPath!, hostMode: hostMode);
    return;
}

var issues = new List<StageUnsupportedIssue>();
var stageStrings = new StageStrings(modelPath!);
var stageApplication = await EventModelHost.LoadModel(modelPath!, issues, strings: stageStrings);
var model = stageApplication?.EventModel;
var scene = stageApplication?.Scene;
if (model is not null)
{
    // Registration starts asynchronously after ApplicationStarted. Validate pure definitions before the host
    // listens or reports ready, then the registrar validates again before it attempts any remote writes.
    _ = StageChronicleDefinitions.BuildEventTypes(model);
    _ = StageChronicleDefinitions.Build(model, EventSequenceId.Log);
}
var eventStore = ContainerEventStoreName.Resolve();
var builder = WebApplication.CreateBuilder(StageHostModeSelection.ConfigurationArguments(args));

builder.Configuration.AddJsonFile(
    Environment.GetEnvironmentVariable("STAGE_CONFIG") is { Length: > 0 } configuredPath
        ? configuredPath
        : Path.Combine(builder.Environment.ContentRootPath, "cratis-stage.json"),
    optional: true,
    reloadOnChange: true);

_ = StageHostModeSelection.Read(builder.Configuration, args, engine);

// Admit modeled ownership before AddCratis, DI/provider resolution, type emission, any endpoint mapping,
// or Chronicle connection. Use one startup snapshot for planning, mapping, and discovery.
var routeOptions = StageHttpRouteOptions.FromConfiguration(builder.Configuration);
var httpSurface = model is null ? null : StageHttpSurface.Create(model, routeOptions);
builder.AddStageCratis(eventStore, programIdentifier: $"Cratis Stage ({eventStore})", routeOptions: routeOptions);
builder.AddStageOrleans();

if (model is not null)
{
    builder.Services.AddSingleton(model);
    builder.Services.AddSingleton<DynamicTypeFactory>();
    builder.Services.AddSingleton<IAppendProducedEvents, ProducedEventAppender>();
    builder.Services.AddHttpContextAccessor();

    // Command handlers retain the provider, which reads the current request at resolution time and holds no caller state.
    builder.Services.AddSingleton<IProvideStageIdentity, StageIdentity>();
    builder.Services.AddControllers();
    builder.Services.AddWorkbenchProxy();
    builder.Services.AddOpenApi(options => options.AddDocumentTransformer<StageOnlyOperationsDocumentTransformer>());
}

builder.Services.AddSingleton<StageEventStoreName>(eventStore);
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedHost | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedPrefix;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();
app.UseSandboxIdentityHeaders();
if (engine == StageRuntimeEngine.EventModel)
{
    StageRuntimeEngineLogging.Deprecated(app.Logger, StageRuntimeEngineSelection.Name(engine));
}
app.UseForwardedHeaders();
app.UseSandboxAuthentication();
app.UseDefaultFiles();
app.UseStaticFiles(StageStaticFileOptions.Create());
app.UseRouting();
app.UseCratisChronicle();

StagePackageEndpoints.Map(app);
if (app.Services.GetService<ExtensionConnections>() is not null)
{
    ExtensionHttpEndpoints.Map(app);
    ExtensionComponentEndpoints.Map(app);
}
SemanticReadModelBrowser.MapEventModel(app);
SemanticHost.MapReadModelBrowserPage(app);

if (issues.Count > 0)
{
    SemanticHost.MapRefused(app, issues, StageRuntimeEngineSelection.Name(engine));
    app.MapGet("/stage/semantic/admission", () => Results.Json(new { engine = StageRuntimeEngineSelection.Name(engine), issues = issues.Select(issue => issue.Details) }, StageJson.Options));
    await app.RunAsync();
    return;
}

StageLog.Running(app.Logger, model!.Name, eventStore);
app.UseWebSockets();
app.MapControllers();
StageEndpointMapper.Map(app, httpSurface!);
app.UseSandboxIdentity(modelPath!);
app.UseCratisArc();
app.MapOpenApi();
app.MapScalarApiReference(options => options.WithDynamicBaseServerUrl());
app.MapWorkbenchProxy(WorkbenchAddress.For(app.Services));

// A model authored on Studio's canvas declares no screens - the canvas cannot record one - so the scene it
// translates to is empty. Rather than serving a frontend that says the model has nothing to show, the screens
// the model implies are synthesized from its slices, and the routes Arc registered for their commands and
// queries are attached so the frontend calls the real application rather than a guessed URL.
var synthesized = SceneSynthesizer.Synthesize(scene!, model);
if (!ReferenceEquals(synthesized, scene))
{
    StageLog.SynthesizedScreens(app.Logger, synthesized.Screens.Count);
}

// Resolved on first read, not here: Arc registers the modeled commands and queries as endpoints while the
// application starts, so asking for them during configuration finds an empty endpoint set and every element
// ends up without the route it is backed by.
var sceneRoutes = new StageSceneRoutes(synthesized, app.Services, app.Logger);

app.MapGet("/stage/status", () => new StageStatus("ready", new StageStatusModel(model.Name), WarmStageHandoff.ReadHandoffId(modelPath!))
{
    Engine = StageRuntimeEngineSelection.Name(engine)
});

// A stage that already runs an application cannot take another one. Leaving the route unmapped answered that
// with 405 Method Not Allowed, which reads as a broken endpoint rather than an occupied stage - and the pool
// looking for somewhere to put a play session treated it as a fault instead of moving on to the next stage.
app.MapPost("/stage/load", () => Results.Conflict());

// Serialized as its runtime type, so that what Stage carries beside the Scene model reaches the runtime.
app.MapGet("/stage/scene", () => Results.Json<object>(sceneRoutes.Scene.ForRuntime(), StageSceneJson.Options));

// What an interaction needs that an element does not: where a command named anywhere in the model is posted.
// Served alongside the scene rather than folded into it, because it answers a question about the running
// application rather than describing what the document says.
app.MapGet("/stage/routes", () => Results.Json(
    StageRoutes.For(sceneRoutes, model),
    StageJson.Options));

// The locales at least one .strings file next to the model declares, and the merged dictionary for one
// of them - a frontend fetches the list to offer a switcher, then a dictionary each time the active
// locale changes, resolving $strings.<key> references at render time rather than compiling them in.
app.MapGet("/stage/locales", () => Results.Json(stageStrings.Locales(), StageJson.Options));
app.MapGet("/stage/strings/{locale}", (string locale) => Results.Json(stageStrings.Dictionary(locale), StageJson.Options));
app.MapFallbackToFile("index.html");
app.Lifetime.ApplicationStarted.Register(() =>
    _ = StageRuntimeRegistrar.RegisterAsync(app.Services, eventStore, model, app.Logger));

await app.RunAsync();
