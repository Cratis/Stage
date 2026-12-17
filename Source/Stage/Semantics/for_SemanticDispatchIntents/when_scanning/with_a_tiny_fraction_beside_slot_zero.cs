// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticDispatchIntents.when_scanning;

public class with_a_tiny_fraction_beside_slot_zero : given.stored_intents
{
    SemanticDispatchIntentInventory _inventory = null!;

    void Because() => _inventory = SemanticDispatchIntents.Scan(
    [
        Stored(2, Content(slot: "{\"fact\":0,\"trigger\":1,\"invocation\":2.0}")),
        Stored(4, Content(slot: "{\"fact\":1e-29,\"trigger\":1,\"invocation\":2}", reference: "other")),
        Stored(6, Content(slot: "{\"fact\":3E1,\"trigger\":1,\"invocation\":2}", reference: "third")),
        Stored(8, Content(slot: "{\"fact\":4,\"trigger\":0e9223372036854775808,\"invocation\":2}", reference: "fourth"))
    ]);

    [Fact] void should_keep_the_integer_slots() => _inventory.Committed.Select(intent => intent.SequenceNumber).ShouldEqual([2UL, 6UL, 8UL]);
    [Fact] void should_read_an_exponent_as_an_integer() => _inventory.Committed[1].Slot.Fact.ShouldEqual(30);
    [Fact] void should_read_a_zero_with_a_huge_exponent_as_zero() => _inventory.Committed[2].Slot.Trigger.ShouldEqual(0);
    [Fact] void should_report_the_fraction_as_unreadable_not_as_a_conflict() => _inventory.Diagnostics.Single().Message.ShouldContain("record 4 has an unreadable 'slot.fact'");
}
