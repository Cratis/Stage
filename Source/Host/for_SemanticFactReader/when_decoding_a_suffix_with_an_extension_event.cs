// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactReader;

public class when_decoding_a_suffix_with_an_extension_event : a_history_with_dispatch_intents
{
    SemanticLogSuffix _suffix = null!;

    void Because() => _suffix = SemanticFactReader.Decode(_plan, [_event, Intent(1, "GiverGaveNoteOnScreen", content: "{not json"), Second(2)], 0, 2, SemanticStorageEvidence.None);

    [Fact] void should_exclude_the_event_from_the_facts() => _suffix.Facts.Length.ShouldEqual(2);
    [Fact] void should_count_every_record() => _suffix.Records.ShouldEqual(3UL);
}
