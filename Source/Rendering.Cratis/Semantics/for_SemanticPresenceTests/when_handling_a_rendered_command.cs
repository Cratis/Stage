// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticPresenceTests.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticPresenceTests;

public class when_handling_a_rendered_command
{
    [Theory]
    [InlineData("String", "\"call back\"")]
    [InlineData("String", "\"\"")]
    [InlineData("NoteText", "\"\"")]
    [InlineData("NoteNumber", "0")]
    [InlineData("NoteKind", "\"urgent\"")]
    [InlineData("Int", "0")]
    [InlineData("Decimal", "0")]
    [InlineData("Bool", "false")]
    [InlineData("Date", "\"2026-01-01\"")]
    [InlineData("DateTime", "\"2026-01-01T00:00:00+00:00\"")]
    [InlineData("Uuid", "\"8f7a9a52-7a0e-4a52-9d3b-0c4f8a0a7c11\"")]
    [InlineData("Detail", "{\"code\":\"a\"}")]
    [InlineData("String[]", "[]")]
    [InlineData("String[]", "[\"a\"]")]
    [InlineData("NoteText[]", "[\"a\"]")]
    public void should_record_a_supplied_value_and_treat_omitted_and_null_as_absent(string type, string note)
    {
        var files = a_rendered_presence_command.Files(a_rendered_presence_command.Source(type));
        RenderedOutput.Errors(files).ShouldBeEmpty();
        RenderedOutput.Warnings(files).ShouldBeEmpty();
        var assembly = RenderedOutput.Load(files);

        var recorded = a_rendered_presence_command.Handle(assembly, $$"""{ "id": "invoice-1", "enabled": true, "note": {{note}} }""");
        Names(recorded).ShouldEqual(["NoteRequested", "NoteRecorded"]);
        var value = recorded[1].GetType().GetProperty("Note")!;
        JsonSerializer.Serialize(value.GetValue(recorded[1]), value.PropertyType, datetime_concept_model.Options)
            .ShouldEqual(JsonSerializer.Serialize(JsonSerializer.Deserialize(note, value.PropertyType, datetime_concept_model.Options), value.PropertyType, datetime_concept_model.Options));

        Names(a_rendered_presence_command.Handle(assembly, $$"""{ "id": "invoice-1", "enabled": false, "note": {{note}} }""")).ShouldEqual(["NoteRequested"]);
        Names(a_rendered_presence_command.Handle(assembly, """{ "id": "invoice-1", "enabled": true, "note": null }""")).ShouldEqual(["NoteRequested", "NoteOmitted"]);
        Names(a_rendered_presence_command.Handle(assembly, """{ "id": "invoice-1", "enabled": true }""")).ShouldEqual(["NoteRequested", "NoteOmitted"]);
    }

    [Fact]
    public void should_not_bypass_the_null_check() =>
        new[] { "Note!", ".Value", "#pragma" }.Where(a_rendered_presence_command.Render(a_rendered_presence_command.Source("Int")).Contains).ShouldBeEmpty();

    [Fact]
    public void should_not_require_an_input_whose_constrained_event_is_only_recorded_when_supplied() =>
        a_rendered_presence_command.Render(a_rendered_presence_command.Source("String", constraint: """
                  constraint UniqueNote
                    unique note on NoteRecorded
            """)).ShouldNotContain("A constrained value is required.");

    static string[] Names(object[] events) => [.. events.Select(@event => @event.GetType().Name)];
}
