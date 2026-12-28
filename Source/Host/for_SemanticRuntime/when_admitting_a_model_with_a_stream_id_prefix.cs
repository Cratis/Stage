// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime;

public class when_admitting_a_model_with_a_stream_id_prefix : Specification
{
    [Fact]
    void should_admit_the_stream_id_prefix()
    {
        var plan = compiled_plan.From("""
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
                      streamId = roomId
                    produces NoteAdded
                      for roomId
                      text = text
                  event NoteAdded
                    text String
            """);
        plan.Model.SemanticVersion.ShouldEqual(SemanticVersion.V89);

        new SemanticRuntimeAdmission(plan).Blocking
            .Any(entry => entry.Details is { } details && details.Contains("STAGE-ESM-016", StringComparison.Ordinal) && details.Contains("stream id prefix", StringComparison.Ordinal))
            .ShouldBeFalse();
    }
}
