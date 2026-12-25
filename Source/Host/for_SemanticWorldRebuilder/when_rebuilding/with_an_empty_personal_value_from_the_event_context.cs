// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_an_empty_personal_value_from_the_event_context : Specification
{
    [Theory]
    [InlineData("String", "causedBy.name")]
    [InlineData("String", "causedBy.subject")]
    [InlineData("DateTime", "occurred")]
    public void should_rebuild_the_event(string primitive, string source) =>
        Rebuilt($"{primitive} pii", source, string.Empty).Facts.Length.ShouldEqual(1);

    [Fact]
    public void should_refuse_an_empty_value_that_is_not_personal() =>
        Catch.Exception(() => Rebuilt("String", "causedBy.name", string.Empty)).ShouldBeOfExactType<SemanticWorldRebuildRefused>();

    [Fact]
    public void should_refuse_another_personal_value() =>
        Catch.Exception(() => Rebuilt("String pii", "causedBy.name", "Someone Else")).ShouldBeOfExactType<SemanticWorldRebuildRefused>();

    static SemanticWorld Rebuilt(string concept, string source, string stored)
    {
        var plan = compiled_plan.From($$"""
            concept Recorded : {{concept}}
            module Records
              feature Registration
                slice StateChange Register
                  command Register
                    id String identifier
                    produces Registered
                      for id
                      value = $context.{{source}}
                  event Registered
                    value Recorded
            """);
        return SemanticWorldRebuilder.Create(plan, [Stored(stored)], 0, evidence: exact_storage.Of(plan));
    }

    static AppendedEventResponse Stored(string value) => new()
    {
        Content = $$"""{"value":"{{value}}"}""",
        Context = new Cratis.Chronicle.Contracts.Sequences.EventContext
        {
            EventType = new Cratis.Chronicle.Contracts.Sequences.EventType { Id = "Registered", Generation = 1 },
            EventSourceId = "record-1",
            SequenceNumber = 0,
            EventSourceType = "Default",
            EventStreamType = "All",
            EventStreamId = "Default",
            Occurred = new() { Value = "2026-09-24T12:00:00.0000000+00:00" },
            CausedBy = new() { Subject = "kari", Name = "Kari Nordmann", UserName = "kari.nordmann" }
        }
    };
}
