// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticDispatchIntents.when_scanning;

public class with_no_intents : given.stored_intents
{
    SemanticDispatchIntentInventory _inventory = null!;

    void Because() => _inventory = SemanticDispatchIntents.Scan([Stored(0, id: "ProjectRegistered")]);

    [Fact] void should_have_no_intents() => _inventory.Committed.ShouldBeEmpty();
    [Fact] void should_have_no_diagnostics() => _inventory.Diagnostics.ShouldBeEmpty();
}
