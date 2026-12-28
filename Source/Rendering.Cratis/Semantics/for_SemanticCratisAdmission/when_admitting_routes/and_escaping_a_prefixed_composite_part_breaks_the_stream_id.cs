// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticCratisAdmission.when_admitting_routes;

public class and_escaping_a_prefixed_composite_part_breaks_the_stream_id : Specification
{
    // Escaping '|' to '%7C' puts a letter in front of the combining mark, so the complete id is not NFC although each part is.
    [Theory]
    [InlineData("|x", true)]
    [InlineData("|\u0327", false)]
    void should_format_only_a_canonical_complete_id(string label, bool formattable)
    {
        var model = invoice_model.Compile("""
            eventsource Booking
              identifier String
              stream Notes
                streamId
                  category String
                  label String
                prefix "p:"
            module Booking
              feature Rooms
                slice StateChange Notes
                  command AddNote
                    roomId String identifier
                    label String
                    stream Booking.Notes
                      streamId
                        category = "b"
                        label = label
                    produces NoteAdded
                      for roomId
                  event NoteAdded
            """);
        var options = new CratisRenderingOptions("Routed", "Routed");
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(model).Plan, CratisRendering.CreateProfile("Routed", options), new(ArtifactRenderScopeKind.Application, model.Application.Id));
        var source = model.Application.EventSources.Single();
        var route = new SemanticFixtureRoute(source.Id, source.Streams.Single().Id)
        {
            StreamIdParts = [new("category", SemanticValue.Text("b")), new("label", SemanticValue.Text(label))]
        };

        SemanticSpecificationRouteRendering.CanFormat(route, new SemanticApplicationContext(request, options)).ShouldEqual(formattable);
    }
}
