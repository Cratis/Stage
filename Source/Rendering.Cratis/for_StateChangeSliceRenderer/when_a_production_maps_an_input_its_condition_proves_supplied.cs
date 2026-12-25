// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Renderers;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_StateChangeSliceRenderer;

public class when_a_production_maps_an_input_its_condition_proves_supplied : Specification
{
    [Theory]
    [InlineData("note != null", "Int")]
    [InlineData("note != null", "String")]
    [InlineData("enabled == true and note != null", "Int")]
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

    static RenderedFile Render(string condition, string type, string target)
    {
        var source = $"""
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
            """;
        var application = new ApplicationSet([new ScreenplayCompiler().Parse(source).Value!]);
        return new StateChangeSliceRenderer().Render(application.Slices.Single(), application, "CratisApp");
    }
}
