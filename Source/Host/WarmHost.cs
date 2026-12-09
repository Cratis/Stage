// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle;
using Cratis.Chronicle.Connections;
using Cratis.Stage.Runtime;
using Microsoft.AspNetCore.HttpOverrides;

namespace Cratis.Stage.Host;

/// <summary>
/// Runs a Stage that waits, warm, to be handed the model it should run.
/// </summary>
/// <remarks>
/// The warm Stage only accepts the handoff: it writes the handed model to the model directory, resets the kernel and
/// exits with <see cref="HandoffExitCode"/> so the supervisor restarts Stage against the model while Chronicle stays warm.
/// </remarks>
internal static class WarmHost
{
    /// <summary>
    /// The exit code that tells the supervisor a model was handed over and Stage should restart against it.
    /// </summary>
    internal const int HandoffExitCode = 42;

    internal const string ModelDirectory = "/eventmodel";

    internal static async Task Run(string[] args, StageRuntimeEngine engine)
    {
        var eventStore = ContainerEventStoreName.Resolve();
        var builder = WebApplication.CreateBuilder(StageHostModeSelection.ConfigurationArguments(args));

        builder.Configuration.AddJsonFile(
            Environment.GetEnvironmentVariable("STAGE_CONFIG") is { Length: > 0 } configuredPath
                ? configuredPath
                : Path.Combine(builder.Environment.ContentRootPath, "cratis-stage.json"),
            optional: true,
            reloadOnChange: true);

        _ = StageHostModeSelection.Read(builder.Configuration, args, engine, warmMode: true);
        var routeOptions = StageHttpRouteOptions.FromConfiguration(builder.Configuration);
        builder.AddStageCratis(eventStore, programIdentifier: $"Cratis Stage ({eventStore})", routeOptions: routeOptions);
        builder.AddStageOrleans();
        builder.Services.AddSingleton<StageEventStoreName>(eventStore);
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedHost | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedPrefix;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });

        var app = Build(builder);
        if (engine == StageRuntimeEngine.EventModel)
        {
            StageRuntimeEngineLogging.Deprecated(app.Logger, StageRuntimeEngineSelection.Name(engine));
        }
        app.UseRouting();
        app.UseCratisChronicle();

        using var handoff = new WarmStageHandoff(ModelDirectory);
        var startedDisposableKernel = string.Equals(Environment.GetEnvironmentVariable("STAGE_WARM_DISPOSABLE_KERNEL"), "true", StringComparison.Ordinal) &&
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable(SandboxRuntimeConventions.ConnectionStringFile));

        app.MapGet("/stage/status", handoff.GetStatus);
        app.MapPost("/stage/load", async (StageLoadRequest request, IChronicleClient chronicleClient, CancellationToken cancellationToken) => await Load(
            handoff,
            request,
            (startedDisposableKernel ? chronicleClient.Options.ConnectionString : null, _ => ResetKernel(chronicleClient, eventStore)),
            () => RestartAgainstTheModel(app),
            cancellationToken));

        await app.RunAsync();
    }

    internal static WebApplication Build(WebApplicationBuilder builder)
    {
        var app = builder.Build();
        app.UseSandboxIdentityHeaders();
        app.UseForwardedHeaders();
        app.UseSandboxAuthentication();
        return app;
    }

    /// <summary>
    /// Hands a model to the warm Stage and answers with what became of the handoff.
    /// </summary>
    /// <param name="handoff">The warm Stage taking the handoff.</param>
    /// <param name="request">The handed model.</param>
    /// <param name="kernel">The reset operation paired with its effective connection, or a null connection if the launcher did not start a disposable kernel.</param>
    /// <param name="accepted">Called once the handoff is accepted, to restart Stage against the model.</param>
    /// <param name="cancellationToken">Cancels the handoff.</param>
    /// <returns><c language="text">202 Accepted</c>, <c language="text">409 Conflict</c> for incompatible storage or an already claimed Stage, or <c language="text">400 Bad Request</c> for a file outside the model directory.</returns>
    internal static async Task<IResult> Load(
        WarmStageHandoff handoff,
        StageLoadRequest request,
        (ChronicleConnectionString? Connection, Func<CancellationToken, Task> Reset) kernel,
        Action accepted,
        CancellationToken cancellationToken)
    {
        // ResetKernelState affects the whole kernel. Do not allow fleet connections even if the first endpoint is local.
        if (kernel.Connection?.ServerAddresses is not [{ Host: "localhost", Port: 35000 }])
        {
            return Results.Conflict("Warm handoff requires the dedicated in-memory Chronicle kernel started by the Stage launcher.");
        }

        var result = await handoff.Load(request, kernel.Reset, cancellationToken);

        if (result == StageHandoffResult.Conflict)
        {
            return Results.Conflict();
        }

        if (result == StageHandoffResult.InvalidPath)
        {
            return Results.BadRequest();
        }

        accepted();
        return Results.Accepted();
    }

    static void RestartAgainstTheModel(WebApplication app)
    {
        Environment.ExitCode = HandoffExitCode;
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100));
            app.Lifetime.StopApplication();
        });
    }

    static async Task ResetKernel(IChronicleClient chronicleClient, string eventStoreName)
    {
        var eventStore = await chronicleClient.GetEventStore(eventStoreName);
        var services = ((Cratis.Chronicle.Contracts.IChronicleServicesAccessor)eventStore.Connection).Services;
        await services.Server.ResetKernelState();
    }
}
