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

internal sealed class SemanticPublicationIntentReceipts(Func<IOccurrences> getOccurrences, string store, string occurrenceId, SemanticAppendDeadline? deadline = null)
{
    internal const int MaximumResponseBytes = 64 * 1024;
    const int ChunkBytes = 48_000;
    const int ManifestVersion = 2;
    static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    readonly SemanticAppendDeadline _deadline = deadline ?? SemanticAppendDeadline.SystemClock;

    internal async Task<string> Record(string intentJson)
    {
        if (Encoding.UTF8.GetByteCount(intentJson) <= MaximumResponseBytes)
        {
            return intentJson;
        }

        var occurrences = getOccurrences();
        var data = Encoding.UTF8.GetBytes(intentJson);
        var attempt = Guid.NewGuid().ToString("N");
        var chunks = ChunkCount(data.Length);
        for (var index = 0; index < chunks; index++)
        {
            var offset = index * ChunkBytes;

            // Base64 needs no JSON escaping. Keep '+' literal so every full chunk is exactly 64,002 bytes.
            var response = $"\"{Convert.ToBase64String(data, offset, Math.Min(ChunkBytes, data.Length - offset))}\"";
            await RecordChunk(occurrences, ChunkKey(attempt, index), response);
        }

        return JsonSerializer.Serialize(new SemanticPublicationManifest(ManifestVersion, attempt, chunks, data.Length, Hash(data)));
    }

    internal async Task<SemanticPublicationIntent> Read(string response)
    {
        try
        {
            return JsonSerializer.Deserialize<IntentHeader>(response)?.Version switch
            {
                SemanticPublicationIntent.CurrentVersion => SemanticPublicationIntent.Parse(response),
                ManifestVersion => await ReadManifest(getOccurrences(), response),
                _ => throw new SemanticPublicationIntentUnavailable()
            };
        }
        catch (Exception error) when (error is JsonException or FormatException or DecoderFallbackException)
        {
            throw new SemanticPublicationIntentUnavailable();
        }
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

    static string ChunkKey(string attempt, int index) => $"publication-chunk:{attempt}:{index.ToString(CultureInfo.InvariantCulture)}";

    static int ChunkCount(int bytes) => ((bytes - 1) / ChunkBytes) + 1;

    static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    async Task RecordChunk(IOccurrences occurrences, string key, string response)
    {
        var request = new RecordEffectReceiptRequest
        {
            EventStore = store,
            Namespace = EventStoreNamespaceName.Default,
            EffectReceipt = new() { OccurrenceId = occurrenceId, EffectKey = key, Response = response },
            Outcome = EffectOutcome.NoEvents
        };
        var result = (await _deadline.Call(context => occurrences.RecordEffectReceipt(request, context))).EnsureSuccess();

        switch (result.Status)
        {
            case EffectReceiptStatus.Recorded:
            case EffectReceiptStatus.AlreadyRecorded when result.Receipt?.Response == response:
                return;
            default:
                throw new SemanticPublicationIntentUnavailable();
        }
    }

    async Task<SemanticPublicationIntent> ReadManifest(IOccurrences occurrences, string response)
    {
        var manifest = ParseManifest(response);

        await using var data = new MemoryStream();
        for (var index = 0; index < manifest.Chunks; index++)
        {
            var chunk = await ReadChunk(occurrences, ChunkKey(manifest.Attempt, index));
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

    async Task<byte[]> ReadChunk(IOccurrences occurrences, string key)
    {
        var request = new GetEffectReceiptRequest
        {
            EventStore = store,
            Namespace = EventStoreNamespaceName.Default,
            OccurrenceId = occurrenceId,
            EffectKey = key
        };
        var receipt = (await _deadline.Call(context => occurrences.GetEffectReceipt(request, context))).EnsureSuccess();
        var response = receipt?.Response ?? throw new SemanticPublicationIntentUnavailable();
        var encoded = JsonSerializer.Deserialize<string>(response) ?? throw new SemanticPublicationIntentUnavailable();
        return Convert.FromBase64String(encoded);
    }

    sealed record IntentHeader(int Version);

    sealed record SemanticPublicationManifest(int Version, string Attempt, int Chunks, int Bytes, string Sha256);
}
