// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Arc.Validation;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.EventSequences;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using OneOf;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateChangeArtifactRenderer.when_routing_a_command;

public class with_a_stream_id_prefix : Specification
{
    const string Source = """
        eventsource Booking
          identifier String
          stream Notes
            streamId String
            prefix "e"
          stream Archive
            streamId String
            prefix "old:"
        module Booking
          feature Rooms
            slice StateChange Notes
              command AddNote
                roomId String identifier
                label String
                stream Booking.Notes
                  streamId = label
                produces NoteAdded
                  for roomId
              event NoteAdded
        """;

    [Theory]
    [InlineData("text", "etext")]
    [InlineData("\u0301x", null)]
    void should_check_the_join_before_returning_a_fact(string label, string? expected)
    {
        var result = Handle(Source, label);
        if (expected is null)
        {
            Assert.IsType<ValidationResult>(result).Members.ShouldContainOnly(["label"]);
            return;
        }
        Assert.IsType<EventForEventSourceId>(result).EventStreamId.Value.ShouldEqual(expected);
    }

    [Fact]
    void should_keep_the_prefix_outside_the_composite_encoding()
    {
        var source = Source.Replace("streamId String\n    prefix \"e\"", "streamId\n      label String\n      category String\n    prefix \"p|%\"", StringComparison.Ordinal)
            .Replace("streamId = label", "streamId\n            label = label\n            category = \"b\"", StringComparison.Ordinal);

        Assert.IsType<EventForEventSourceId>(Handle(source, "a|a")).EventStreamId.Value.ShouldEqual("p|%a%7Ca|b");
    }

    [Fact]
    void should_refuse_a_later_composite_part_whose_escaping_breaks_the_id()
    {
        // The part itself is NFC; escaping '|' to '%7C' puts a letter in front of the combining mark.
        var source = Source.Replace("streamId String\n    prefix \"e\"", "streamId\n      category String\n      label String\n    prefix \"p:\"", StringComparison.Ordinal)
            .Replace("streamId = label", "streamId\n            category = \"b\"\n            label = label", StringComparison.Ordinal);

        Assert.IsType<ValidationResult>(Handle(source, "|\u0327")).Members.ShouldContainOnly(["label"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    void should_resolve_a_property_keyed_production_with_its_own_prefix(bool commandRoute)
    {
        var source = Source.Replace("      event NoteAdded", "        produces Archived\n          for roomId\n          stream Booking.Archive\n            streamId = label\n      event NoteAdded\n      event Archived", StringComparison.Ordinal);
        if (!commandRoute)
        {
            source = source.Replace("        stream Booking.Notes\n          streamId = label\n", string.Empty, StringComparison.Ordinal);
        }

        var events = Assert.IsType<IEnumerable<EventForEventSourceId>>(Handle(source, "text"), exactMatch: false).ToArray();

        events.Select(@event => @event.EventStreamId.Value).ShouldEqual([commandRoute ? "etext" : EventStreamId.Default, "old:text"]);
    }

    static object Handle(string source, string label)
    {
        var plan = invoice_model.Plan(invoice_model.Compile(source));
        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        var files = plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs" && !artifact.RelativePath.StartsWith("Frontend/", StringComparison.Ordinal))
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan())));
        var type = RenderedOutput.Load(files).GetTypes().Single(candidate => candidate.Name == "AddNote");
        var result = type.GetMethod("Handle")!.Invoke(Activator.CreateInstance(type, "room-1", label), null)!;
        return result is IOneOf choice ? choice.Value : result;
    }
}
