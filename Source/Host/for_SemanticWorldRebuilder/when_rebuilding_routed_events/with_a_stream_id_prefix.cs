// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding_routed_events;

public class with_a_stream_id_prefix : given.a_routed_event
{
    [Theory]
    [InlineData("x", "x", false)]
    [InlineData("saltEpd:x", "saltEpd:x", false)]
    [InlineData("saltEpd:x", "saltEpd:saltEpd:x", true)]
    void should_require_the_prefix_and_strip_it_once_for_literal_matching(string key, string stored, bool accepted)
    {
        _plan = compiled_plan.From(a_routed_runtime.Source
            .Replace("streamId Period", "streamId Period\n    prefix \"saltEpd:\"", StringComparison.Ordinal)
            .Replace("streamId = period", $"streamId = \"{key}\"", StringComparison.Ordinal));
        _event.Context.EventStreamId = stored;

        if (!accepted)
        {
            Assert.Throws<SemanticWorldRebuildRefused>(() => SemanticWorldRebuilder.Create(_plan, [_event], 0));
            return;
        }

        SemanticWorldRebuilder.Create(_plan, [_event], 0).Facts.Single().Route!.StreamId.ShouldEqual(stored);
    }

    [Fact]
    void should_strip_the_prefix_before_decoding_composite_parts()
    {
        _plan = compiled_plan.From(with_a_composite_stream_id.CompositeSource.Replace("    streamId\n", "    prefix \"p|%\"\n    streamId\n", StringComparison.Ordinal));
        _event.Context.EventStreamId = "p|%2026-10|2026";

        SemanticWorldRebuilder.Create(_plan, [_event], 0).Facts.Single().Route!.StreamId.ShouldEqual("p|%2026-10|2026");
    }
}
