// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Chronicle;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Occurrences;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using NSubstitute;
using Xunit;

using AppendResult = Cratis.Chronicle.Contracts.Commands.CommandResult<Cratis.Chronicle.Contracts.Sequences.AppendManyResponse>;
using EventSequenceId = Cratis.Chronicle.EventSequences.EventSequenceId;

namespace Cratis.Stage.Host.for_SemanticFactAppender;

public class when_restarting_with_a_changed_public_seed : given.a_translating_application
{
    readonly List<string> _published = [];

    async Task Establish()
    {
        var receipts = new HashSet<(string Occurrence, string Effect)>();
        var occurrences = Substitute.For<IOccurrences>();
        occurrences.GetEffectReceipt(Arg.Any<GetEffectReceiptRequest>()).Returns(call =>
        {
            var request = call.Arg<GetEffectReceiptRequest>();
            return QueryResult<EffectReceiptRecordResponse?>.Success(Guid.Empty, receipts.Contains((request.OccurrenceId, request.EffectKey))
                ? new() { OccurrenceId = request.OccurrenceId }
                : null);
        });
        var store = await _client.GetEventStore(new EventStoreName("Compliance"));
        var services = for_SemanticChronicleRegistration.given.seed_services.WithOccurrences(_contracts, occurrences);
        ((IChronicleServicesAccessor)store.Connection).Services.Returns(services);
        _contracts.Sequences.AppendManyForEventSources(Arg.Any<AppendManyForEventSourcesRequest>()).Returns(call =>
        {
            var request = call.Arg<AppendManyForEventSourcesRequest>();
            if (request.EventSequenceId != EventSequenceId.Outbox) return AppendResult.Success(Guid.Empty, new() { IsSuccess = true });

            if (request.EffectReceipt is { } receipt && !receipts.Add((receipt.OccurrenceId, receipt.EffectKey)))
            {
                return AppendResult.Success(Guid.Empty, new() { IsSuccess = true, EffectAlreadyRecorded = true });
            }

            foreach (var entry in request.Events)
            {
                using var json = JsonDocument.Parse(entry.Content);
                _published.Add(json.RootElement.GetProperty("status").GetString()!);
            }

            return AppendResult.Success(Guid.Empty, new() { IsSuccess = true });
        });
    }

    async Task Because()
    {
        const string source = "order-1";
        var shipped = _plan.Events.Values.Single(contract => contract.Name == "OrderShipped");
        await SemanticChronicleRegistration.Register(_client, "Compliance", _plan, Seeds("packed"));
        await SemanticChronicleRegistration.Register(_client, "Compliance", _plan, Seeds("shipped"));

        SemanticSeedPlan Seeds(string status)
        {
            var fact = new SemanticFact(shipped.Id, SemanticValue.Text(source), [new(shipped.Properties.Single().Id, SemanticValue.Text(status))]);
            return new([new(source, [fact])], []);
        }
    }

    [Fact] void should_start_without_republishing_the_seed() => Assert.Equal(["packed"], _published);
}
