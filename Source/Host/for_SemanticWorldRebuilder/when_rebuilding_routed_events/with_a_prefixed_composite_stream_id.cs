// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding_routed_events;

public class with_a_prefixed_composite_stream_id : given.a_routed_event
{
    SemanticWorld _world = null!;

    void Establish()
    {
        _plan = compiled_plan.From(with_a_composite_stream_id.CompositeSource.Replace("\n    streamId\n", "\n    prefix \"p|%\"\n    streamId\n", StringComparison.Ordinal));
        _event.Context.EventStreamId = "p|%2026-10|2026";
    }

    void Because() => _world = SemanticWorldRebuilder.Create(_plan, [_event], 0);

    [Fact] void should_strip_the_prefix_before_decoding_the_parts() => _world.Facts.Single().Route!.StreamId.ShouldEqual("p|%2026-10|2026");
}
