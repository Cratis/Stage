// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Host.for_SemanticChronicleRegistration.given;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticChronicleRegistration;

public class when_restarting_over_a_log_with_dispatch_intents : a_seeding_store
{
    readonly List<SemanticModelLoadDiagnostic> _notes = [];
    SemanticRebuiltWorld _rebuilt = null!;

    void Establish()
    {
        Prepare("""
            seed
              for "mug"
                ProductListed
                  name = "Stoneware mug"
                  price = 12.5
                  featured = true
                  tags none
              for "tee"
                ProductListed
                  name = "Organic cotton tee"
                  price = 24
                  featured = false
                  tags none
            """,
            tail: 3);
        var seeded = SemanticSeeds.Stored(_plan, _seeds.Groups.SelectMany(group => group.Facts), 0, _seeds.Occurred).ToArray();
        seeded[1].Context.SequenceNumber = 2;
        _contracts.Sequences.FromSequenceNumber(Arg.Any<FromSequenceNumberRequest>()).Returns(
            QueryResult<IEnumerable<AppendedEventResponse>>.Success(Guid.Empty, [seeded[0], Intent(1, 1, "{\"causeOccurrenceId\":\"c\",\"slot\":{\"fact\":0,\"trigger\":0,\"invocation\":0},\"dispatchRef\":\"r\"}"), seeded[1], Intent(3, 2, "{}")]));
    }

    async Task Because() => _rebuilt = await SemanticChronicleRegistration.RegisterAndRebuild(_client, Store, new SemanticReplayPlan(_plan), _seeds, notes: _notes);

    [Fact] void should_rebuild_the_record_tail() => Assert.Equal(3UL, _rebuilt.Tail);
    [Fact] void should_leave_the_intents_out_of_the_world() => Assert.Equal(2, _rebuilt.World.Facts.Length);
    [Fact] void should_report_the_recorded_intent_count() => Assert.Contains("1 recorded", Assert.Single(_notes, note => note.Code == "STAGE-ESM-097").Message);
    [Fact] void should_report_the_unknown_generation() => Assert.Single(_notes, note => note.Code == "STAGE-ESM-096");
    [Fact] void should_not_register_the_intent_event_type() => Assert.DoesNotContain(SemanticDispatchIntents.EventTypeId, _storedSchemas.Keys);
    [Fact] void should_not_append() => Assert.Empty(_appends);

    static AppendedEventResponse Intent(ulong sequence, uint generation, string content) => new()
    {
        Context = new()
        {
            EventType = new() { Id = SemanticDispatchIntents.EventTypeId, Generation = generation },
            EventSourceId = "intent-source",
            SequenceNumber = sequence
        },
        Content = content
    };
}
