// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticPublicationIntentReceipts;

[PerFactSpecificationLifecycle]
public class when_reading_a_manifest_with_a_missing_or_altered_chunk : given.intent_receipts
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    async Task should_refuse_the_committed_intent(bool removeChunk)
    {
        var manifest = await SemanticPublicationIntentReceipts.Record(() => _occurrences, Store, OccurrenceId, OversizedIntentJson());
        var key = _responses.Keys.First();
        if (removeChunk)
        {
            _responses.Remove(key);
        }
        else
        {
            var bytes = Convert.FromBase64String(JsonSerializer.Deserialize<string>(_responses[key]!)!);

            // Keep the same size and valid JSON after reconstruction. Only the hash can detect this change.
            bytes[Array.IndexOf(bytes, (byte)'x')] = (byte)'y';
            _responses[key] = JsonSerializer.Serialize(Convert.ToBase64String(bytes));
        }

        var error = await Catch.Exception(() => SemanticPublicationIntentReceipts.Read(() => _occurrences, Store, OccurrenceId, manifest));
        error.ShouldBeOfExactType<SemanticPublicationIntentUnavailable>();
    }
}
