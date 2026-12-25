// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Specifications;
using Cratis.Stage.Contracts;
using Xunit;

namespace Cratis.Stage.Runtime.for_ProducedEventPayloads.when_building;

public class and_conditions_test_presence
{
    [Theory]
    [InlineData("{}", "NoteOmitted")]
    [InlineData("""{ "note": null }""", "NoteOmitted")]
    [InlineData("""{ "note": "" }""", "NoteRecorded")]
    [InlineData("""{ "note": "null" }""", "NoteRecorded")]
    [InlineData("""{ "note": 0 }""", "NoteRecorded")]
    [InlineData("""{ "note": false }""", "NoteRecorded")]
    [InlineData("""{ "note": [] }""", "NoteRecorded")]
    public void should_treat_only_an_omitted_or_null_input_as_absent(string payload, string expected) =>
        Build(payload, """
                    produces when note != null
                      NoteRecorded
                    produces when note == null
                      NoteOmitted
            """).ShouldContainOnly(expected);

    // Another property as comparand has no value here, which compares as empty text. Only a supplied non-empty value differs from it.
    [Theory]
    [InlineData("{}", false, false)]
    [InlineData("""{ "note": null }""", false, true)]
    [InlineData("""{ "note": "" }""", true, false)]
    [InlineData("""{ "note": "text" }""", false, true)]
    [InlineData("""{ "note": 0 }""", false, true)]
    public void should_not_read_a_comparand_it_cannot_evaluate_as_null(string payload, bool equal, bool different)
    {
        Build(payload, """
                    produces when note == other
                      NoteRecorded
            """).Length.ShouldEqual(equal ? 1 : 0);
        Build(payload, """
                    produces when note != other
                      NoteRecorded
            """).Length.ShouldEqual(different ? 1 : 0);
    }

    static string[] Build(string payload, string produces)
    {
        var model = EventModelLoader.LoadFromSource($"""
            module Billing
              feature Invoices
                slice StateChange AddingNotes
                  command AddNote
                    note String optional
                    other String optional
            {produces}
                  event NoteRecorded
                  event NoteOmitted
            """);
        var command = model.Collections.Single().Modules.Single().Features.Single().Slices.Single().Command!;
        var events = ProducedEventPayloads.Build(command.Produces, JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(payload)!, DateTimeOffset.UnixEpoch, new Dictionary<string, string>());
        return [.. events.Select(@event => @event.EventType)];
    }
}
