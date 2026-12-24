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

    [Fact]
    public void should_not_read_a_comparand_it_cannot_evaluate_as_null() =>
        Build("{}", """
                    produces when note == other
                      NoteRecorded
            """).ShouldBeEmpty();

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
