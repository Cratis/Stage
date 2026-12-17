// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticChronicleRegistration.given;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticChronicleRegistration;

public class when_seeding_a_source_only_a_dispatch_intent_names : a_seeding_store
{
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
            tail: 1);
        var seeded = SemanticSeeds.Stored(_plan, _seeds.Groups[0].Facts, 0, _seeds.Occurred).ToArray();
        var intent = new AppendedEventResponse
        {
            Context = new()
            {
                EventType = new() { Id = SemanticDispatchIntents.EventTypeId, Generation = 1 },
                EventSourceId = "tee",
                SequenceNumber = 1
            },
            Content = "{}"
        };
        _contracts.Sequences.FromSequenceNumber(Arg.Any<FromSequenceNumberRequest>()).Returns(
            QueryResult<IEnumerable<AppendedEventResponse>>.Success(Guid.Empty, [.. seeded, intent]));
    }

    async Task Because() => await SemanticChronicleRegistration.Register(_client, Store, _plan, _seeds);

    [Fact] void should_still_seed_the_source_the_intent_names() => _appends.SelectMany(append => append.Events).Select(@event => @event.EventSourceId).ShouldContainOnly(["tee"]);
}
