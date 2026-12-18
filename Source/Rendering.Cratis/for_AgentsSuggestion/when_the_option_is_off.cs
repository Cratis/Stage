// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_AgentsSuggestion;

public class when_the_option_is_off : given.a_model_with_queries_and_commands
{
    CratisPlanResult _result = null!;

    void Because() => _result = Plan(Loaded);

    [Fact] void should_not_suggest_agents() => _result.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldNotContain(SuggestionCode);
}
