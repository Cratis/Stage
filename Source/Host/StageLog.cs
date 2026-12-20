// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Host;

/// <summary>
/// Structured log messages for the engine host.
/// </summary>
internal static partial class StageLog
{
    [LoggerMessage(LogLevel.Information, "Stage running event model '{ModelName}' as event store '{EventStore}'")]
    internal static partial void Running(ILogger logger, string modelName, string eventStore);

    [LoggerMessage(LogLevel.Information, "Endpoint {Method} {Route} is known as {Names}")]
    internal static partial void EndpointConsidered(ILogger logger, string method, string route, string names);

    [LoggerMessage(LogLevel.Information, "Synthesized {ScreenCount} screen(s) for a model that declares none")]
    internal static partial void SynthesizedScreens(ILogger logger, int screenCount);

    [LoggerMessage(LogLevel.Warning, "No MongoDB storage is configured for the Stage silo, so grain state is kept in memory: the ability-invocation ledger, inbound deliveries, workflow runs and jobs do not survive a restart, and 'once' abilities are refused. Set Stage:Orleans:ConnectionString (or Stage:Orleans:ConnectionStringFile) to keep it durable, or set Stage:Orleans:Storage=InMemory to choose memory and silence this warning. A later major release will refuse to start without one of them.")]
    internal static partial void SiloGrainStorageFellBackToMemory(ILogger logger);

    [LoggerMessage(LogLevel.Warning, "Scene element '{ElementId}' has no route: {Diagnostic}")]
    internal static partial void RouteNotResolved(ILogger logger, string elementId, string diagnostic);

    [LoggerMessage(LogLevel.Warning, "Rendered around {Kind} '{Artifact}': {Details}")]
    internal static partial void RenderedAround(ILogger logger, string kind, string artifact, string details);

    [LoggerMessage(LogLevel.Warning, "{Code}: {Message} {Source}")]
    internal static partial void SeedLeftOut(ILogger logger, string code, string message, string? source);

    [LoggerMessage(LogLevel.Information, "Sandbox API callers act as persona '{Persona}' (roles: {Roles})")]
    internal static partial void SandboxPersonaSelected(ILogger logger, string persona, string roles);

    [LoggerMessage(LogLevel.Information, "Sandbox users are on: callers act as the user a development tool selects ({Users}); the single server-selected persona is off")]
    internal static partial void SandboxUsersOffered(ILogger logger, string users);

    [LoggerMessage(LogLevel.Warning, "Sandbox persona '{Persona}' skips policy '{Policy}': {Reason}")]
    internal static partial void SandboxPersonaPolicySkipped(ILogger logger, string persona, string policy, string reason);
}
