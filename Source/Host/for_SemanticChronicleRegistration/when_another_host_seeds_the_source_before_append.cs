// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticChronicleRegistration.given;
using NSubstitute;
using Xunit;

using AppendResult = Cratis.Chronicle.Contracts.Commands.CommandResult<Cratis.Chronicle.Contracts.Sequences.AppendManyResponse>;

namespace Cratis.Stage.Host.for_SemanticChronicleRegistration;

public class when_another_host_seeds_the_source_before_append : a_seeding_store
{
    readonly List<AppendedEventResponse> _history = [];
    SemanticWorld _world = null!;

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
            """);
        var winner = SemanticSeeds.Stored(_plan, _seeds.Groups.Single().Facts, 0, _seeds.Occurred).Single();
        _contracts.Sequences.TailSequenceNumber(Arg.Any<TailSequenceNumberRequest>()).Returns(_ =>
            QueryResult<EventSequenceTailResponse>.Success(Guid.Empty, new() { SequenceNumber = _history.Count == 0 ? ulong.MaxValue : (ulong)_history.Count - 1 }));
        _contracts.Sequences.FromSequenceNumber(Arg.Any<FromSequenceNumberRequest>()).Returns(_ =>
            QueryResult<IEnumerable<AppendedEventResponse>>.Success(Guid.Empty, _history));
        _contracts.Sequences.AppendManyForEventSources(Arg.Any<AppendManyForEventSourcesRequest>()).Returns(call =>
        {
            _history.Add(winner);
            var request = call.Arg<AppendManyForEventSourcesRequest>();
            if (request.ConcurrencyScopes?.Any(scope => scope.EventSourceId == "mug" && scope.Scope.EventSourceId && scope.Scope.ExpectsNoMatchingEvent) == true)
            {
                return AppendResult.Success(Guid.Empty, new()
                {
                    HasConcurrencyViolations = true,
                    ConcurrencyViolations = [new() { ActualSequenceNumber = 0, ExpectedSequenceNumber = ulong.MaxValue }]
                });
            }

            _history.Add(SemanticSeeds.Stored(_plan, _seeds.Groups.Single().Facts, 1, _seeds.Occurred).Single());
            return AppendResult.Success(Guid.Empty, new() { IsSuccess = true });
        });
    }

    async Task Because() => _world = await SemanticChronicleRegistration.Register(_client, Store, _plan, _seeds);

    [Fact] void should_leave_only_the_winning_seed_in_history() => _history.Count.ShouldEqual(1);
    [Fact] void should_start_with_the_winning_seed() => _world.Facts.Length.ShouldEqual(1);
}
