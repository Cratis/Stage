// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Chronicle.Contracts.Occurrences;
using Cratis.Specifications;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticPublicationIntentReceipts;

[PerFactSpecificationLifecycle]
public class when_recording_an_intent_within_one_receipt : given.intent_receipts
{
    [Theory]
    [InlineData(0)]
    [InlineData(65_536)]
    async Task should_store_version_one_inline_without_writing_chunk_receipts(int targetBytes)
    {
        var payloadBytes = Math.Max(0, targetBytes - Encoding.UTF8.GetByteCount(IntentJson(string.Empty)));
        var json = IntentJson(new string('x', payloadBytes));
        var response = await SemanticPublicationIntentReceipts.Record(() => _occurrences, Store, OccurrenceId, json);

        response.ShouldEqual(json);
        await _occurrences.DidNotReceive().RecordEffectReceipt(Arg.Any<RecordEffectReceiptRequest>());
        var read = await SemanticPublicationIntentReceipts.Read(() => _occurrences, Store, OccurrenceId, response);
        read.Serialize().ShouldEqual(json);
        await _occurrences.DidNotReceive().GetEffectReceipt(Arg.Any<GetEffectReceiptRequest>());
    }
}
