// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;


public class with_a_missing_dispatch_intent_record : given.a_history_with_dispatch_intents
{
    Exception? _error;

    void Because() => _error = Catch.Exception(() => SemanticWorldRebuilder.Create(_plan, [_event, Second(2)], 2));

    [Fact] void should_refuse_the_incomplete_log() => _error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
}
