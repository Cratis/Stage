// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Semantics;
using ChronicleExternalServices = Cratis.Chronicle.Contracts.ExternalServices;
using ChronicleProjections = Cratis.Chronicle.Contracts.Projections;
using ChronicleReadModels = Cratis.Chronicle.Contracts.ReadModels;
using ChronicleSecurity = Cratis.Chronicle.Contracts.Security;
using ChronicleSinks = Cratis.Chronicle.Contracts.Sinks;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Lowers the external services and the read models stored in them to the Chronicle contracts the kernel registers, so the
/// kernel's external service sink writes them whichever kernel Stage runs against.
/// </summary>
/// <remarks>
/// The semantic engine decides commands, read models and queries in process, so a read model that a sink stores in an external
/// service is still held in the world; what the kernel adds is the write to the service. Only a read model a flat projection
/// produces is mirrored, since the mirror must be exact; a read model a reducer folds, or a projection the mirror cannot express, is
/// reported with the reason and stays in process. The model says what a service does, never where it is: the base URL of each
/// service comes from the caller.
/// </remarks>
public static class SemanticExternalSinkMirrors
{
    /// <summary>The sink type of the external service sink.</summary>
    public const string ExternalServiceSinkTypeId = "ExternalService";

    /// <summary>
    /// Lowers every external service a sink uses, and every read model stored in one.
    /// </summary>
    /// <param name="plan">The execution plan of the model being run.</param>
    /// <param name="sinks">The sinks of the application.</param>
    /// <param name="baseUrlOf">Gets the base URL of a service, by the name of the service.</param>
    /// <returns>The services and mirrors to register, and the read models left in process; empty when the model stores nothing in an external service.</returns>
    public static ExternalSinkMirrors Lower(SemanticExecutionPlan plan, RealizedSinks sinks, Func<string, string> baseUrlOf)
    {
        var chosen = new List<(SemanticId ReadModel, RealizedSink Sink)>();
        foreach (var (readModel, name) in sinks.ReadModels)
        {
            if (sinks.Declarations.FirstOrDefault(declaration => declaration.Name == name) is { External: not null } sink)
            {
                chosen.Add((readModel, sink));
            }
        }

        if (chosen.Count == 0) return ExternalSinkMirrors.None;

        var used = chosen.Select(entry => entry.Sink.External!.Service).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var services = sinks.ExternalServices.Where(service => used.Contains(service.Name)).Select(service => Service(service, baseUrlOf(service.Name))).ToArray();
        var mirrors = new List<ExternalSinkMirror>();
        var left = new List<ExternalSinkNotMirrored>();
        foreach (var (readModelId, sink) in chosen.OrderBy(entry => plan.ReadModels[entry.ReadModel].Name, StringComparer.Ordinal))
        {
            var readModelName = plan.ReadModels[readModelId].Name;
            var projection = plan.Projections.Values.FirstOrDefault(candidate => candidate.ReadModel == readModelId);
            if (projection is null)
            {
                left.Add(new(readModelName, "no projection produces it, so it is folded in process and nothing writes it to the service."));
                continue;
            }

            if (!SemanticProjectionMirrors.TryLower(plan, projection, out var readModel, out var mirror, out var reason))
            {
                left.Add(new(readModelName, reason));
                continue;
            }

            readModel!.Sink = Sink(sink.External!);
            mirrors.Add(new(readModel, mirror!));
        }

        return new(services, mirrors, left);
    }

    static ChronicleSinks.SinkDefinition Sink(SemanticExternalSink external) =>
        new()
        {
            ConfigurationId = Guid.Empty,
            TypeId = ExternalServiceSinkTypeId,
            ExternalService = new()
            {
                Service = external.Service,
                Upsert = external.Upsert,
                Remove = external.Remove,
                Read = external.Read,
                Replay = external.Replay == SemanticSinkReplay.None ? ChronicleSinks.ExternalServiceReplay.Disallowed : ChronicleSinks.ExternalServiceReplay.Allowed
            }
        };

    static ChronicleExternalServices.ExternalServiceDefinition Service(SemanticExternalService service, string baseUrl)
    {
        var grpc = service.Protocol == SemanticServiceProtocol.Grpc;
        return new()
        {
            Id = service.Name,
            Name = service.Name,
            Endpoint = new()
            {
                Type = grpc ? ChronicleExternalServices.ExternalServiceEndpointType.Grpc : ChronicleExternalServices.ExternalServiceEndpointType.Http,
                Http = new()
                {
                    Url = baseUrl,
                    ManagedIdentity = service.ManagedIdentity is { } identity
                        ? new ChronicleSecurity.ManagedIdentityAuthorization { Scope = identity.Scope, ClientId = identity.ClientId ?? string.Empty }
                        : null
                },
                Writes = new()
                {
                    AllowWrites = service.AllowsWrites,
                    Operations = service.Operations.ToDictionary(operation => operation.Name, Operation, StringComparer.Ordinal)
                }
            }
        };
    }

    static ChronicleExternalServices.ExternalServiceOperation Operation(SemanticServiceOperation operation) =>
        new()
        {
            Role = operation.Role switch
            {
                SemanticServiceOperationRole.Remove => ChronicleExternalServices.ExternalServiceOperationRole.Remove,
                SemanticServiceOperationRole.Read => ChronicleExternalServices.ExternalServiceOperationRole.Read,
                _ => ChronicleExternalServices.ExternalServiceOperationRole.Upsert
            },
            Method = operation.Route is null ? operation.Method : operation.Method.ToUpperInvariant(),
            Route = operation.Route ?? string.Empty,
            Headers = new Dictionary<string, string>(operation.Headers, StringComparer.Ordinal),
            Body = operation.SendsBody ? ChronicleExternalServices.ExternalServiceOperationBody.ReadModel : ChronicleExternalServices.ExternalServiceOperationBody.Empty,
            KeyField = operation.KeyField ?? string.Empty,
            BodyField = operation.BodyField ?? string.Empty,

            // Secrets are names the kernel resolves when it builds the request; the mirror never carries a value.
            HeaderSecrets = new Dictionary<string, string>(operation.SecretHeaders, StringComparer.Ordinal),
            BodySecrets = new Dictionary<string, string>(operation.BodySecrets, StringComparer.Ordinal),
            Idempotency = operation.Idempotency switch
            {
                SemanticServiceOperationIdempotency.Idempotent => ChronicleExternalServices.ExternalServiceOperationIdempotency.Idempotent,
                SemanticServiceOperationIdempotency.NotIdempotent => ChronicleExternalServices.ExternalServiceOperationIdempotency.NotIdempotent,
                _ => ChronicleExternalServices.ExternalServiceOperationIdempotency.Unspecified
            }
        };
}

/// <summary>
/// The Chronicle contracts that make the kernel write read models to external services.
/// </summary>
/// <param name="Services">The external services to register before the read models that use them.</param>
/// <param name="Mirrors">The read models and projections to register, each read model with the external service sink.</param>
/// <param name="NotMirrored">The read models left in process, with the reason.</param>
public sealed record ExternalSinkMirrors(
    IReadOnlyList<ChronicleExternalServices.ExternalServiceDefinition> Services,
    IReadOnlyList<ExternalSinkMirror> Mirrors,
    IReadOnlyList<ExternalSinkNotMirrored> NotMirrored)
{
    /// <summary>
    /// Gets the mirrors of a model that stores nothing in an external service.
    /// </summary>
    public static ExternalSinkMirrors None { get; } = new([], [], []);

    /// <summary>
    /// Gets whether there is nothing to register.
    /// </summary>
    public bool IsEmpty => Services.Count == 0 && Mirrors.Count == 0;
}

/// <summary>
/// A read model stored in an external service, with the projection that produces it.
/// </summary>
/// <param name="ReadModel">The Chronicle read model definition, with the external service sink.</param>
/// <param name="Projection">The Chronicle projection definition.</param>
public sealed record ExternalSinkMirror(ChronicleReadModels.ReadModelDefinition ReadModel, ChronicleProjections.ProjectionDefinition Projection);

/// <summary>
/// A read model stored in an external service that the kernel does not write.
/// </summary>
/// <param name="ReadModel">The name of the read model.</param>
/// <param name="Reason">Why the kernel does not write it.</param>
public sealed record ExternalSinkNotMirrored(string ReadModel, string Reason);
