// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay;
using Cratis.Screenplay.Syntax;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Emission;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer.given;
using Cratis.Stage.Rendering.Cratis.Renderers;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_StateChangeSliceRenderer;

public class when_a_production_maps_an_input_its_condition_proves_supplied : Specification
{
    [Theory]
    [InlineData("note != null", "Int")]
    [InlineData("note != null", "Date")]
    [InlineData("note != null", "NoteKind")]
    [InlineData("enabled == true and note != null", "Int")]
    [InlineData("note == null", "Int")]
    [InlineData("note == null", "String")]
    [InlineData("note == null", "Int[]")]
    [InlineData("enabled == true or note != null", "String")]
    public void should_refuse_to_fill_the_required_event_property(string condition, string type)
    {
        var error = Catch.Exception(() => Render(condition, type, type));

        error.ShouldBeOfExactType<UnsupportedPresenceProduction>();
        error.Message.ShouldContain("STAGE-CRATIS-PRESENCE-001");
        var refusal = (UnsupportedPresenceProduction)error;
        (refusal.CommandName, refusal.FullSlicePath, refusal.EventName, refusal.EventProperty, refusal.Input).ShouldEqual(("AddNote", "Billing.Invoices.AddingNotes", "NoteRecorded", "note", "note"));
    }

    [Theory]
    [InlineData("note != null", "Int optional", "if (Note != null)")]
    [InlineData("note == null", "Int optional", "if (Note == null)")]
    [InlineData("enabled == true", "Int optional", "if (Enabled == true)")]
    public void should_keep_the_output_when_the_event_accepts_an_absent_value(string condition, string target, string guard)
    {
        var content = Render(condition, "Int", target).Content;

        content.ShouldContain(guard);
        content.ShouldContain("new NoteRecorded(Note)");
    }

    // C# passes a nullable reference on after the emitted null check, so this output is kept.
    [Theory]
    [InlineData("String")]
    [InlineData("NoteText")]
    [InlineData("NoteDetails")]
    [InlineData("Int[]")]
    public async Task should_keep_output_that_compiles_when_the_input_is_a_reference(string type)
    {
        var output = new InMemoryCodeOutput();
        var renderer = new CratisRenderer(new a_stub_scaffolder(), new Dictionary<SliceType, ISliceRenderer> { [SliceType.StateChange] = new StateChangeSliceRenderer() }, output);

        await renderer.Render([Parse("note != null", type, type)], new DirectoryInfo(Path.GetTempPath()), TextWriter.Null, TextWriter.Null);

        var content = output.Files.Single(file => file.Content.Contains("record AddNote", StringComparison.Ordinal)).Content;
        content.ShouldContain("if (Note != null)");
        content.ShouldContain("new NoteRecorded(Note)");
        string.Join(Environment.NewLine, RenderedOutput.Errors(output.Files)).ShouldEqual(string.Empty);
        RenderedOutput.Warnings(output.Files).Where(warning => warning.Contains("CS86", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    static RenderedFile Render(string condition, string type, string target)
    {
        var application = new ApplicationSet([Parse(condition, type, target)]);
        return new StateChangeSliceRenderer().Render(application.Slices.Single(), application, "CratisApp");
    }

    static ApplicationSyntax Parse(string condition, string type, string target) =>
        new ScreenplayCompiler().Parse($"""
            concept NoteText : String
            concept NoteKind : Enum
              Call
              Letter
            type NoteDetails
              title String
            module Billing
              feature Invoices
                slice StateChange AddingNotes
                  command AddNote
                    id String identifier
                    enabled Bool
                    note {type} optional
                    produces when {condition}
                      NoteRecorded
                        for id
                        note = note
                  event NoteRecorded
                    note {target}
            """).Value!;
}
