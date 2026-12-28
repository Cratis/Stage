// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_CratisEsmSupport;

public class when_planning_a_model_with_a_stream_id_prefix : Specification
{
    ArtifactRenderPlan _plan = null!;

    void Because()
    {
        var model = invoice_model.Compile("""
            eventsource Booking
              stream Notes
                streamId String
                prefix "note:"
            module Booking
              feature Rooms
                slice StateChange Notes
                  command AddNote
                    roomId String identifier
                    text String
                    stream Booking.Notes
                      streamId = "room-1"
                    produces NoteAdded
                      for roomId
                      text = text
                  event NoteAdded
                    text String
            """);
        _plan = invoice_model.Plan(model);
    }

    [Fact] void should_plan_the_model() => _plan.Success.ShouldBeTrue();
    [Fact] void should_append_to_the_prefixed_stream_id() =>
        Encoding.UTF8.GetString(_plan.Artifacts.Single(artifact => artifact.RelativePath.EndsWith("/AddNote.cs", StringComparison.Ordinal)).Bytes.AsSpan())
            .ShouldContain("EventStreamId = \"note:room-1\"");
}
