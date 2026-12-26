// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_CratisEsmSupport;

// Ignoring the prefix would generate code that stores and reads events in the wrong stream.
public class when_planning_a_model_with_a_stream_id_prefix : Specification
{
    [Fact]
    void should_plan_no_files_and_name_the_prefix()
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
                    produces NoteAdded
                      for roomId
                      text = text
                  event NoteAdded
                    text String
            """);
        model.SemanticVersion.ShouldEqual(SemanticVersion.V89);

        var plan = invoice_model.Plan(model);

        plan.Success.ShouldBeFalse();
        plan.Artifacts.ShouldBeEmpty();
        var refusal = plan.Diagnostics.Single(diagnostic => diagnostic.Code == "STAGE-ESM-016");
        refusal.Message.ShouldContain("stream id prefix");
        refusal.Message.ShouldContain("#1564");
    }

    [Fact]
    void should_refuse_the_member_in_a_version_that_is_audited_later() =>
        EsmRangeSurface.Gated.ShouldContain("SemanticEventStream.StreamIdPrefix");
}
