// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Realization;

/// <summary>
/// Reads and writes the external services and external sinks inside the hashed sinks input, so declaring a service, changing one of its
/// operations or pointing a sink at another service reaches the render digest even though the model's revision does not move.
/// </summary>
internal static class ExternalServicesInput
{
    const string HttpProtocol = "http";
    const string GrpcProtocol = "grpc";
    const string UpsertRole = "upsert";
    const string RemoveRole = "remove";
    const string ReadRole = "read";
    const string AllowedReplay = "allowed";
    const string NoReplay = "none";
    const string IdempotentStatement = "idempotent";
    const string NotIdempotentStatement = "not-idempotent";

    static readonly HashSet<string> _safeToRepeatVerbs = new(["GET", "PUT", "DELETE", "HEAD", "OPTIONS"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Writes the services in their declared order.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The wire form.</returns>
    internal static WireService[] Write(ImmutableArray<SemanticExternalService> services) =>
        [.. services.Select(service => new WireService(
            service.Name,
            service.Protocol == SemanticServiceProtocol.Grpc ? GrpcProtocol : HttpProtocol,
            service.AllowsWrites,
            [.. service.Operations.Select(operation => new WireOperation(
                operation.Name,
                RoleName(operation.Role),
                operation.Method,
                operation.Route,
                operation.Headers.IsEmpty ? null : new SortedDictionary<string, string>(operation.Headers, StringComparer.Ordinal),
                operation.SendsBody,
                operation.KeyField,
                operation.BodyField,
                StatedIdempotency(operation.Idempotency),
                Sorted(operation.SecretHeaders),
                Sorted(operation.BodySecrets)))],
            service.ManagedIdentity is { } identity ? new WireManagedIdentity(identity.Scope, identity.ClientId) : null))];

    /// <summary>
    /// Writes an external sink.
    /// </summary>
    /// <param name="sink">The sink.</param>
    /// <returns>The wire form.</returns>
    internal static WireExternalSink Write(SemanticExternalSink sink) =>
        new(sink.Service, sink.Upsert, sink.Remove, sink.Read, ReplayName(sink.Replay), sink.StatedReplay is { } stated ? ReplayName(stated) : null);

    /// <summary>
    /// Reads the services.
    /// </summary>
    /// <param name="wire">The wire form; <see langword="null"/> when the input carries none.</param>
    /// <param name="services">The services.</param>
    /// <returns>Whether the wire form is well formed.</returns>
    internal static bool TryRead(WireService[]? wire, out ImmutableArray<SemanticExternalService> services)
    {
        services = [];
        if (wire is null) return true;
        var read = new List<SemanticExternalService>();
        foreach (var service in wire)
        {
            if (string.IsNullOrWhiteSpace(service.Name) || service.Operations is null) return false;
            SemanticServiceProtocol protocol;
            switch (service.Protocol)
            {
                case HttpProtocol:
                    protocol = SemanticServiceProtocol.Http;
                    break;
                case GrpcProtocol:
                    protocol = SemanticServiceProtocol.Grpc;
                    break;
                default:
                    return false;
            }

            var operations = new List<SemanticServiceOperation>();
            foreach (var operation in service.Operations)
            {
                if (string.IsNullOrWhiteSpace(operation.Name) || string.IsNullOrWhiteSpace(operation.Method) || RoleOf(operation.Role) is not { } role) return false;
                if (StatedIdempotencyOf(operation.Idempotency) is not { } idempotency) return false;
                if (!ValidSecretNames(operation.SecretHeaders) || !ValidSecretNames(operation.BodySecrets)) return false;
                operations.Add(new(
                    operation.Name,
                    role,
                    operation.Method,
                    operation.Route,
                    (operation.Headers ?? []).ToImmutableDictionary(StringComparer.Ordinal),
                    operation.SendsBody,
                    operation.KeyField,
                    operation.BodyField)
                {
                    Idempotency = idempotency,
                    IsIdempotent = IsIdempotent(role, service.Protocol == GrpcProtocol, operation.Method, idempotency),
                    SecretHeaders = (operation.SecretHeaders ?? []).ToImmutableDictionary(StringComparer.Ordinal),
                    BodySecrets = (operation.BodySecrets ?? []).ToImmutableDictionary(StringComparer.Ordinal)
                });
            }

            if (service.ManagedIdentity is { } identity && string.IsNullOrWhiteSpace(identity.Scope)) return false;
            read.Add(new(service.Name, protocol, service.AllowsWrites, [.. operations])
            {
                ManagedIdentity = service.ManagedIdentity is { } stated ? new SemanticServiceManagedIdentity(stated.Scope!, stated.ClientId) : null
            });
        }

        services = [.. read];
        return true;
    }

    /// <summary>
    /// Reads an external sink.
    /// </summary>
    /// <param name="wire">The wire form.</param>
    /// <param name="sink">The sink.</param>
    /// <returns>Whether the wire form is well formed.</returns>
    internal static bool TryRead(WireExternalSink wire, out SemanticExternalSink? sink)
    {
        sink = null;
        if (string.IsNullOrWhiteSpace(wire.Service) || string.IsNullOrWhiteSpace(wire.Upsert) || string.IsNullOrWhiteSpace(wire.Read)) return false;
        if (wire.Remove is not null && string.IsNullOrWhiteSpace(wire.Remove)) return false;
        var replay = wire.Replay switch
        {
            AllowedReplay => SemanticSinkReplay.Allowed,
            NoReplay => SemanticSinkReplay.None,
            _ => (SemanticSinkReplay?)null
        };
        if (replay is null) return false;
        SemanticSinkReplay? stated = null;
        if (wire.StatedReplay is not null)
        {
            stated = wire.StatedReplay switch
            {
                AllowedReplay => SemanticSinkReplay.Allowed,
                NoReplay => SemanticSinkReplay.None,
                _ => null
            };
            if (stated is null) return false;
        }

        sink = new(wire.Service, wire.Upsert, wire.Remove, wire.Read, replay.Value) { StatedReplay = stated };
        return true;
    }

    /// <summary>
    /// Checks that the services and the external sinks agree: unique names, writes allowed, and every operation a sink names exists with the role the sink uses it for.
    /// </summary>
    /// <param name="declarations">The declared sinks.</param>
    /// <param name="services">The declared services.</param>
    /// <returns>Whether the external declarations are consistent.</returns>
    internal static bool Consistent(IReadOnlyList<RealizedSink> declarations, ImmutableArray<SemanticExternalService> services)
    {
        var byName = new Dictionary<string, SemanticExternalService>(StringComparer.OrdinalIgnoreCase);
        foreach (var service in services)
        {
            if (!byName.TryAdd(service.Name, service)) return false;
            var operations = new HashSet<string>(StringComparer.Ordinal);
            if (service.Operations.Any(operation => !operations.Add(operation.Name))) return false;
        }

        foreach (var sink in declarations.Where(declaration => declaration.External is not null))
        {
            var external = sink.External!;
            if (sink.Kind != SemanticSinkKind.ReadModels || !byName.TryGetValue(external.Service, out var service) || !service.AllowsWrites) return false;
            if (!Uses(service, external.Upsert, SemanticServiceOperationRole.Upsert) || !Uses(service, external.Read, SemanticServiceOperationRole.Read)) return false;
            if (external.Remove is not null && !Uses(service, external.Remove, SemanticServiceOperationRole.Remove)) return false;
        }

        return true;
    }

    static bool Uses(SemanticExternalService service, string name, SemanticServiceOperationRole role) =>
        service.Operations.Any(operation => operation.Name == name && operation.Role == role);

    static SortedDictionary<string, string>? Sorted(ImmutableDictionary<string, string> values) =>
        values.IsEmpty ? null : new SortedDictionary<string, string>(values, StringComparer.Ordinal);

    static bool ValidSecretNames(SortedDictionary<string, string>? secrets) => secrets?.Values.All(name => !string.IsNullOrWhiteSpace(name)) ?? true;

    static string ReplayName(SemanticSinkReplay replay) => replay == SemanticSinkReplay.None ? NoReplay : AllowedReplay;

    static string? StatedIdempotency(SemanticServiceOperationIdempotency idempotency) => idempotency switch
    {
        SemanticServiceOperationIdempotency.Idempotent => IdempotentStatement,
        SemanticServiceOperationIdempotency.NotIdempotent => NotIdempotentStatement,
        _ => null
    };

    static SemanticServiceOperationIdempotency? StatedIdempotencyOf(string? statement) => statement switch
    {
        null => SemanticServiceOperationIdempotency.Unspecified,
        IdempotentStatement => SemanticServiceOperationIdempotency.Idempotent,
        NotIdempotentStatement => SemanticServiceOperationIdempotency.NotIdempotent,
        _ => null
    };

    // Mirrors the effective rule the compiler applies: as stated, otherwise by the HTTP verb (RFC 9110); an unstated gRPC operation is not idempotent; a read is inherently safe.
    static bool IsIdempotent(SemanticServiceOperationRole role, bool grpc, string method, SemanticServiceOperationIdempotency stated)
    {
        if (role == SemanticServiceOperationRole.Read) return true;
        if (stated != SemanticServiceOperationIdempotency.Unspecified) return stated == SemanticServiceOperationIdempotency.Idempotent;
        return !grpc && _safeToRepeatVerbs.Contains(method);
    }

    static string RoleName(SemanticServiceOperationRole role) => role switch
    {
        SemanticServiceOperationRole.Remove => RemoveRole,
        SemanticServiceOperationRole.Read => ReadRole,
        _ => UpsertRole
    };

    static SemanticServiceOperationRole? RoleOf(string? role) => role switch
    {
        UpsertRole => SemanticServiceOperationRole.Upsert,
        RemoveRole => SemanticServiceOperationRole.Remove,
        ReadRole => SemanticServiceOperationRole.Read,
        _ => null
    };

    internal sealed record WireOperation(string? Name, string? Role, string? Method, string? Route, SortedDictionary<string, string>? Headers, bool SendsBody, string? KeyField, string? BodyField, string? Idempotency = null, SortedDictionary<string, string>? SecretHeaders = null, SortedDictionary<string, string>? BodySecrets = null);

    internal sealed record WireManagedIdentity(string? Scope, string? ClientId);

    internal sealed record WireService(string? Name, string? Protocol, bool AllowsWrites, WireOperation[]? Operations, WireManagedIdentity? ManagedIdentity = null);

    internal sealed record WireExternalSink(string? Service, string? Upsert, string? Remove, string? Read, string? Replay, string? StatedReplay = null);
}
