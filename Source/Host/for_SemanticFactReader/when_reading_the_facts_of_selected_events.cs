// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactReader;

public class when_reading_the_facts_of_selected_events : for_SemanticChronicleRegistration.given.a_compliance_store
{
    readonly List<FromSequenceNumberRequest> _requests = [];
    ImmutableArray<SemanticFact> _facts;

    void Establish()
    {
        var contract = _plan.Events.Values.Single();
        SemanticFact Fact(string source) => new(contract.Id, SemanticValue.Text(source), [.. contract.Properties.Select(property => new SemanticPropertyValue(property.Id, property.Name == "number" ? SemanticValue.Number(37) : SemanticValue.Text(source)))]);
        var stored = SemanticSeeds.Stored(_plan, [Fact("first"), Fact("second"), Fact("third")], 4, DateTimeOffset.UnixEpoch).Reverse().ToArray();
        _contracts.Sequences.FromSequenceNumber(Arg.Do<FromSequenceNumberRequest>(_requests.Add)).Returns(QueryResult<IEnumerable<AppendedEventResponse>>.Success(Guid.Empty, stored));
    }

    async Task Because() => _facts = await new SemanticFactReader(_client, new StageEventStoreName("Compliance"), _plan).Read([_plan.Events.Keys.Single()], 5);

    [Fact] void should_ask_for_those_events_only() => JsonSerializer.Serialize(_requests.Select(request => (request.FromEventSequenceNumber, request.EventTypeIds)).Select(request => $"{request.FromEventSequenceNumber} {request.EventTypeIds}")).ShouldEqual("[\"0 Registered\"]");
    [Fact] void should_return_the_facts_through_the_requested_event_in_log_order() => string.Join(',', _facts.Select(fact => ((SemanticTextValue)fact.Destination).Value)).ShouldEqual("first,second");
}
