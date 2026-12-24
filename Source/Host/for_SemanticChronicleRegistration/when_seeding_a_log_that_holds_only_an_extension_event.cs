// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticChronicleRegistration.given;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticChronicleRegistration;

public class when_seeding_a_log_that_holds_only_an_extension_event : a_seeding_store
{
    void Establish()
    {
        Prepare(
            """
            seed
              for "tee"
                ProductListed
                  name = "Organic cotton tee"
                  price = 24
                  featured = false
                  tags none
            """,
            tail: 0);
        var note = new AppendedEventResponse
        {
            Context = new()
            {
                EventType = new() { Id = "GiverGaveNoteOnScreen", Generation = 1 },
                EventSourceId = "note",
                SequenceNumber = 0
            },
            Content = "{}"
        };
        _contracts.Sequences.FromSequenceNumber(Arg.Any<FromSequenceNumberRequest>()).Returns(QueryResult<IEnumerable<AppendedEventResponse>>.Success(Guid.Empty, [note]));
    }

    async Task Because() => await SemanticChronicleRegistration.Register(_client, Store, _plan, _seeds);

    [Fact] void should_seed_the_model() => _appends.SelectMany(append => append.Events).Select(@event => @event.EventSourceId).ShouldContainOnly(["tee"]);
}
