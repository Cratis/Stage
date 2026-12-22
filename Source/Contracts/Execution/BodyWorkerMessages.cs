// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering.Model;

namespace Cratis.Stage.Contracts.Execution;

/// <summary>The line protocol shared by the supervisor and target worker.</summary>
public static class BodyWorkerMessages
{
    /// <summary>The supported protocol version.</summary>
    public const int ProtocolVersion = 4;

    /// <summary>The bounded stderr marker used when the managed heap is exhausted.</summary>
    public const string OutOfMemoryMarker = "STAGE-BODY-WORKER-OOM";

    /// <summary>Gets the canonical wire serializer settings.</summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new RenderIdentityJsonConverter<SemanticId>(ReadTypeTarget, value => value.ToString()) }
    };

    static SemanticId ReadTypeTarget(string? value)
    {
        // Primitive type references have no semantic target.
        if (value is { Length: 0 }) return default;
        return value is not null && SemanticId.TryParse(value, out var id) ? id : throw new JsonException("Invalid compute type target.");
    }
}

/// <summary>The worker's startup handshake.</summary>
/// <param name="Kind">The handshake message kind.</param>
/// <param name="ProtocolVersion">The protocol version the worker speaks.</param>
/// <param name="WorkerVersion">The worker build version.</param>
public sealed record BodyWorkerHello(string Kind, int ProtocolVersion, string WorkerVersion);

/// <summary>A correlated request, with exactly one operation on the pipe.</summary>
/// <param name="Id">The correlation id echoed by the response.</param>
/// <param name="Kind">The single operation requested.</param>
public sealed record BodyWorkerRequest(string Id, string Kind)
{
    /// <summary>Gets the model path used only by the compile role.</summary>
    public string? ModelPath { get; init; }

    /// <summary>Gets the optional Screenplay catalog path used for this compilation.</summary>
    public string? CatalogPath { get; init; }

    /// <summary>Gets the application name used to preserve the loaded model's identity.</summary>
    public string? ApplicationName { get; init; }

    /// <summary>Gets the scaffold profile version whose target framework selects the reference pack, or null for the default version 3.</summary>
    public string? ProfileVersion { get; init; }

    /// <summary>Gets whether a specification Screenplay refuses is left out of the compiled model instead of failing the compile. Absent means strict.</summary>
    public bool AllowRefusedSpecifications { get; init; }

    /// <summary>Gets the cache path holding compiled units.</summary>
    public string? CacheDirectory { get; init; }

    /// <summary>Gets the admitted unit identity for evaluation.</summary>
    public BodyUnitEntry? Unit { get; init; }

    /// <summary>Gets the invocation's tagged values.</summary>
    public BodyEvaluationRequest? Evaluation { get; init; }
}

/// <summary>A correlated compile or evaluation response.</summary>
/// <param name="Id">The correlation id of the request answered.</param>
public sealed record BodyWorkerResponse(string Id)
{
    /// <summary>Gets the compilation result.</summary>
    public BodyUnitManifest? Manifest { get; init; }

    /// <summary>Gets the evaluation result.</summary>
    public BodyEvaluation? Evaluation { get; init; }
}
