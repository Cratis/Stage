// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor.when_settling_reactions;

public class with_tagged_productions : given.a_reaction_plan
{
    void Establish() => Compile(
        "reaction Worker\n  when Started\n    item\n    produces Followed\n      tag audit\n      item = item",
        "then Followed\n  for \"one\"\n  item = \"one\"\n  tag audit");

    Task Because() => Execute();

    [Fact] void should_verify_tags_on_the_reaction_production() => AssertMatchesReference();
}
