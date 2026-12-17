// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticDispatchIntents.when_scanning;

public class with_conflicting_intents_for_one_slot : given.stored_intents
{
    SemanticDispatchIntentInventory _inventory = null!;

    void Because() => _inventory = SemanticDispatchIntents.Scan(
    [
        Stored(2, Content(reference: "one")),
        Stored(4, Content(reference: "two")),
        Stored(6, Content(slot: "{\"fact\":9,\"trigger\":0,\"invocation\":0}"))
    ]);

    [Fact] void should_keep_only_the_other_slot() => _inventory.Committed.Select(intent => intent.SequenceNumber).ShouldEqual([6UL]);
    [Fact] void should_report_one_diagnostic() => _inventory.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["STAGE-ESM-096"]);
    [Fact] void should_name_both_sequence_numbers() => _inventory.Diagnostics[0].Message.ShouldContain("2, 4");
}
