// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticPublicationIntentReceipts;

public class when_recording_an_intent_larger_than_one_receipt : given.intent_receipts
{
    [Fact]
    async Task should_round_trip_a_multibyte_payload_across_receipts_within_the_size_limit()
    {
        var json = OversizedIntentJson();
        var response = await SemanticPublicationIntentReceipts.Record(() => _occurrences, Store, OccurrenceId, json);

        (_responses.Count > 1).ShouldBeTrue();
        _responses.Values.Append(response).All(value => Encoding.UTF8.GetByteCount(value!) <= 65_536).ShouldBeTrue();
        var read = await SemanticPublicationIntentReceipts.Read(() => _occurrences, Store, OccurrenceId, response);
        read.Serialize().ShouldEqual(SemanticPublicationIntent.Parse(json).Serialize());
    }
}
