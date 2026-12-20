// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticChronicleRegistration.given;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticChronicleRegistration;

public class when_a_seed_conflicts_with_existing_history : a_seeding_store
{
    Exception? _error;

    void Establish()
    {
        const string WithConstraint = """
                  constraint UniqueProductName
                    unique name on ProductListed
                  event ProductListed
            """;
        var model = Model.Replace("      event ProductListed", WithConstraint, StringComparison.Ordinal);
        Prepare("""
            seed
              for "mug"
                ProductListed
                  name = "Stoneware mug"
                  price = 12.5
                  featured = true
                  tags none
            """,
            tail: 0,
            model: model);
        var existing = SemanticSeeds.Stored(_plan, _seeds.Groups.Single().Facts, 0, _seeds.Occurred).Single();
        existing.Context.EventSourceId = "original";
        _contracts.Sequences.FromSequenceNumber(Arg.Any<FromSequenceNumberRequest>()).Returns(
            QueryResult<IEnumerable<AppendedEventResponse>>.Success(Guid.Empty, [existing]));
    }

    async Task Because() => _error = await Catch.Exception(() => SemanticChronicleRegistration.Register(_client, Store, _plan, _seeds));

    [Fact] void should_refuse_startup() => _error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
    [Fact] void should_leave_the_existing_history_untouched() => _appends.ShouldBeEmpty();
}
