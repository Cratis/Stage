// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactReader;


public class when_decoding_a_suffix_with_a_dispatch_intent : a_history_with_dispatch_intents
{
    SemanticLogSuffix _suffix = null!;

    void Because() => _suffix = SemanticFactReader.Decode(_plan, [_event, Intent(1, content: "{not json"), Second(2)], 0, 2, SemanticStorageEvidence.None);

    [Fact] void should_exclude_the_intent_from_the_facts() => Assert.Equal(2, _suffix.Facts.Length);
    [Fact] void should_count_every_record() => Assert.Equal(3UL, _suffix.Records);
}
