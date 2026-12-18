// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactReader;


public class when_decoding_an_incomplete_suffix : a_history_with_dispatch_intents
{
    Exception? _error;

    void Because() => _error = Catch.Exception(() => SemanticFactReader.Decode(_plan, [_event, Second(2)], 0, 2, SemanticStorageEvidence.None));

    [Fact] void should_refuse_the_suffix() => _error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
}
