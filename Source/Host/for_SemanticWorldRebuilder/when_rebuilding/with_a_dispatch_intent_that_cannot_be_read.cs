// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;


public class with_a_dispatch_intent_that_cannot_be_read : given.a_history_with_dispatch_intents
{
    [Theory]
    [InlineData(2u, "{}")]
    [InlineData(1u, "{not json")]
    void should_not_refuse_the_rebuild(uint generation, string content) =>
        Assert.Single(SemanticWorldRebuilder.Create(_plan, [_event, Intent(1, generation: generation, content: content)], 1).Facts);
}
