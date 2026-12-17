// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;


public class with_only_a_dispatch_intent : given.a_history_with_dispatch_intents
{
    Cratis.Screenplay.Semantics.Execution.SemanticWorld _world = null!;

    void Because() => _world = SemanticWorldRebuilder.Create(_plan, [Intent(0)], 0);

    [Fact] void should_give_an_empty_world() => Assert.Empty(_world.Facts);
}
