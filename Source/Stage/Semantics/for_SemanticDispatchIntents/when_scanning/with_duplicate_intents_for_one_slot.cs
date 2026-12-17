// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticDispatchIntents.when_scanning;

public class with_duplicate_intents_for_one_slot : given.stored_intents
{
    SemanticDispatchIntentInventory _inventory = null!;

    void Because() => _inventory = SemanticDispatchIntents.Scan([Stored(7), Stored(4)]);

    [Fact] void should_keep_the_first_sequence() => _inventory.Committed.Select(intent => intent.SequenceNumber).ShouldEqual([4UL]);
    [Fact] void should_have_no_diagnostics() => _inventory.Diagnostics.ShouldBeEmpty();
}
