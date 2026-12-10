// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cratis.Chronicle;
using Cratis.Chronicle.Contracts.Commands;
using Cratis.Chronicle.Contracts.Occurrences;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Storage.Occurrences;

namespace Cratis.Stage.Semantics;

internal static class SemanticPublicationIntentReceipts
{
    internal const int MaximumResponseBytes = 64 * 1024;
    const int ChunkBytes = 48_000;
    const int ManifestVersion = 2;
    static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    internal static async Task<string> Record(Func<IOccurrences> getOccurrences, string store, string occurrenceId, string intentJson)
    {
        if (Encoding.UTF8.GetByteCount(intentJson) <= MaximumResponseBytes)
        {
            return intentJson;
        }

        var scope = new ReceiptScope(getOccurrences(), store, occurrenceId);
        var data = Encoding.UTF8.GetBytes(intentJson);
        var attempt = Guid.NewGuid().ToString("N");
        var chunks = ChunkCount(data.Length);
        for (var index = 0; index < chunks; index++)
        {
            var offset = index * ChunkBytes;

            // Base64 needs no JSON escaping. Keep '+' literal so every full chunk is exactly 64,002 bytes.
            var response = $"\"{Convert.ToBase64String(data, offset, Math.Min(ChunkBytes, data.Length - offset))}\"";
            await RecordChunk(scope, ChunkKey(attempt, index), response);
        }

        return JsonSerializer.Serialize(new SemanticPublicationManifest(ManifestVersion, attempt, chunks, data.Length, Hash(data)));
    }

    internal static async Task<SemanticPublicationIntent> Read(Func<IOccurrences> getOccurrences, string store, string occurrenceId, string response)
    {
        try
        {
            return JsonSerializer.Deserialize<IntentHeader>(response)?.Version switch
            {
                SemanticPublicationIntent.CurrentVersion => SemanticPublicationIntent.Parse(response),
                ManifestVersion => await ReadManifest(new(getOccurrences(), store, occurrenceId), response),
                _ => throw new SemanticPublicationIntentUnavailable()
            };
        }
        catch (Exception error) when (error is JsonException or FormatException or DecoderFallbackException)
        {
            throw new SemanticPublicationIntentUnavailable();
        }
    }

    static async Task RecordChunk(ReceiptScope scope, string key, string response)
    {
        var result = (await scope.Occurrences.RecordEffectReceipt(new()
        {
            EventStore = scope.Store,
            Namespace = EventStoreNamespaceName.Default,
            EffectReceipt = new() { OccurrenceId = scope.OccurrenceId, EffectKey = key, Response = response },
            Outcome = EffectOutcome.NoEvents
        })).EnsureSuccess();

        switch (result.Status)
        {
            case EffectReceiptStatus.Recorded:
            case EffectReceiptStatus.AlreadyRecorded when result.Receipt?.Response == response:
                return;
            default:
                throw new SemanticPublicationIntentUnavailable();
        }
    }

    static async Task<SemanticPublicationIntent> ReadManifest(ReceiptScope scope, string response)
    {
        var manifest = ParseManifest(response);

        await using var data = new MemoryStream();
        for (var index = 0; index < manifest.Chunks; index++)
        {
            var chunk = await ReadChunk(scope, ChunkKey(manifest.Attempt, index));
            if (chunk.Length != Math.Min(ChunkBytes, manifest.Bytes - (index * ChunkBytes)))
            {
                throw new SemanticPublicationIntentUnavailable();
            }

            data.Write(chunk);
        }

        var bytes = data.GetBuffer().AsSpan(0, (int)data.Length);
        if (Hash(bytes) != manifest.Sha256)
        {
            throw new SemanticPublicationIntentUnavailable();
        }

        return SemanticPublicationIntent.Parse(_strictUtf8.GetString(bytes));
    }

    static SemanticPublicationManifest ParseManifest(string response)
    {
        var manifest = JsonSerializer.Deserialize<SemanticPublicationManifest>(response);
        if (manifest is not { Bytes: > MaximumResponseBytes, Sha256.Length: 64 } ||
            !Guid.TryParseExact(manifest.Attempt, "N", out _) || manifest.Chunks != ChunkCount(manifest.Bytes))
        {
            throw new SemanticPublicationIntentUnavailable();
        }

        return manifest;
    }

    static async Task<byte[]> ReadChunk(ReceiptScope scope, string key)
    {
        var receipt = (await scope.Occurrences.GetEffectReceipt(new()
        {
            EventStore = scope.Store,
            Namespace = EventStoreNamespaceName.Default,
            OccurrenceId = scope.OccurrenceId,
            EffectKey = key
        })).EnsureSuccess();
        var response = receipt?.Response ?? throw new SemanticPublicationIntentUnavailable();
        var encoded = JsonSerializer.Deserialize<string>(response) ?? throw new SemanticPublicationIntentUnavailable();
        return Convert.FromBase64String(encoded);
    }

    static string ChunkKey(string attempt, int index) => $"publication-chunk:{attempt}:{index.ToString(CultureInfo.InvariantCulture)}";

    static int ChunkCount(int bytes) => ((bytes - 1) / ChunkBytes) + 1;

    static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    readonly record struct ReceiptScope(IOccurrences Occurrences, string Store, string OccurrenceId);

    sealed record IntentHeader(int Version);

    sealed record SemanticPublicationManifest(int Version, string Attempt, int Chunks, int Bytes, string Sha256);
}
