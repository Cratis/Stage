// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_AgentsSuggestion;

public class when_the_model_already_has_an_agents_block : given.a_model_with_queries_and_commands
{
    CratisPlanResult _without = null!;
    CratisPlanResult _with = null!;

    protected override string Agents => """
        agents
          tokens personal
          query AllBooks
            scope read
            description "Read all books."
        """;

    void Because()
    {
        _without = Plan(Loaded);
        _with = Plan(Loaded, suggest: true);
    }

    [Fact] void should_not_suggest_agents() => _with.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldNotContain(SuggestionCode);
    [Fact] void should_keep_existing_diagnostics_unchanged() => _with.Diagnostics.SequenceEqual(_without.Diagnostics).ShouldBeTrue();
}
