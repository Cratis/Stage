// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_unique_empty_personal_values : Specification
{
    [Theory]
    [InlineData("String", "\"\"")]
    [InlineData("Uuid", "\"\"")]
    [InlineData("Date", "\"\"")]
    [InlineData("DateTime", "\"\"")]
    [InlineData("Int", "0")]
    [InlineData("Decimal", "0")]
    public void should_rebuild_events_that_share_one(string primitive, string stored) =>
        Rebuilt($"{primitive} pii", stored).Facts.Length.ShouldEqual(2);

    [Theory]
    [InlineData("String", "\"\"")]
    [InlineData("Int", "0")]
    public void should_refuse_events_that_share_a_value_that_is_not_personal(string primitive, string stored) =>
        Catch.Exception(() => Rebuilt(primitive, stored)).ShouldBeOfExactType<SemanticWorldRebuildRefused>();

    [Theory]
    [InlineData("String", "\"text\"")]
    [InlineData("Int", "37")]
    public void should_refuse_events_that_share_another_personal_value(string primitive, string stored) =>
        Catch.Exception(() => Rebuilt($"{primitive} pii", stored)).ShouldBeOfExactType<SemanticWorldRebuildRefused>();

    static SemanticWorld Rebuilt(string concept, string stored)
    {
        var plan = compiled_plan.From($$"""
            concept Claimed : {{concept}}
            module Records
              feature Registration
                slice StateChange Register
                  command Register
                    id String identifier
                    value Claimed
                    produces Registered
                      for id
                      value = value
                  constraint UniqueValue
                    unique value on Registered
                  event Registered
                    value Claimed
            """);
        return SemanticWorldRebuilder.Create(plan, [Stored(0, stored), Stored(1, stored)], 1, evidence: exact_storage.Of(plan));
    }

    static AppendedEventResponse Stored(ulong number, string value) => new()
    {
        Content = $$"""{"value":{{value}}}""",
        Context = new Cratis.Chronicle.Contracts.Sequences.EventContext
        {
            EventType = new Cratis.Chronicle.Contracts.Sequences.EventType { Id = "Registered", Generation = 1 },
            EventSourceId = $"record-{number}",
            SequenceNumber = number,
            EventSourceType = "Default",
            EventStreamType = "All",
            EventStreamId = "Default",
            Occurred = new() { Value = "2026-09-24T12:00:00.0000000+00:00" }
        }
    };
}
