// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticDispatchIntents.when_scanning;

public class with_well_formed_intents : given.stored_intents
{
    SemanticDispatchIntentInventory _inventory = null!;

    void Because() => _inventory = SemanticDispatchIntents.Scan(
    [
        Stored(5, Content("b", "{\"fact\":2.0,\"trigger\":0,\"invocation\":0}", "ref-b")),
        Stored(3, "{\"causeOccurrenceId\":\"a\",\"slot\":{\"fact\":0,\"trigger\":1,\"invocation\":2},\"dispatchRef\":\"ref-a\",\"extra\":true}")
    ]);

    [Fact] void should_decode_in_sequence_order() => _inventory.Committed.Select(intent => intent.SequenceNumber).ShouldEqual([3UL, 5UL]);
    [Fact] void should_decode_the_fields() => _inventory.Committed[0].ShouldEqual(new SemanticDispatchIntent(3, "a", new(0, 1, 2), "ref-a"));
    [Fact] void should_accept_an_integral_decimal_number() => _inventory.Committed[1].Slot.ShouldEqual(new SemanticDispatchSlot(2, 0, 0));
    [Fact] void should_have_no_diagnostics() => _inventory.Diagnostics.ShouldBeEmpty();
}
