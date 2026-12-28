// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Declarative.for_DeclarativeArtifactRenderPlanner;

public class when_planning_a_model_with_a_stream_id_prefix : given.a_declarative_planner
{
    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = Planner().Plan(Request(Profile(Archive()), """
        eventsource Booking
          stream Notes
            streamId String
            prefix "note:"
        module Booking
          feature Rooms
            slice StateChange Notes
              command AddNote
                roomId String identifier
                stream Booking.Notes
                  streamId = roomId
                produces NoteAdded
                  for roomId
              event NoteAdded
        """));

    [Fact] void should_plan_no_artifacts() => _plan.Artifacts.ShouldBeEmpty();
    [Fact]
    void should_identify_the_unsupported_stream() =>
        _plan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "STAGE-DECL-014" &&
            diagnostic.Message.Contains("Booking.Notes", StringComparison.Ordinal) &&
            diagnostic.Message.Contains("render model v1", StringComparison.Ordinal));
}
