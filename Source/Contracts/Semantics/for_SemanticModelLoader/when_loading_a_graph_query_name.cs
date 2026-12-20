// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Diagnostics;
using Xunit;

namespace Cratis.Stage.Contracts.Semantics.for_SemanticModelLoader;

public class when_loading_a_graph_query_name : given.a_source_tree
{
    [Theory]
    [InlineData("Find", true)]
    [InlineData("FindByGraph", false)]
    async Task should_report_a_name_clash_only_when_both_queries_share_the_name(string graphQuery, bool clashes)
    {
        await File.WriteAllTextAsync(Path.Combine(_root, "nested", "source.play"), $$"""
            module People
              feature Memberships
                slice StateView Browse
                  graph Organization
                    node Person
                      personId Uuid key
                    node Group
                      groupId Uuid key
                    edge MemberOf source Person target Group
                  readmodel Membership
                    personId Uuid key
                    groupId Uuid
                  query Find => Membership[]
                  query {{graphQuery}} => Membership[] graph Organization
                    match person:Person -link:MemberOf-> group:Group
                    return
                      personId = person.personId
                      groupId = group.groupId
            """);

        var result = await SemanticModelLoader.LoadAsync(_root, [], null, "People");

        var nameClashes = result.Diagnostics.Where(diagnostic => diagnostic.Code == "PLAY1232");
        if (clashes)
        {
            Assert.False(result.Success);
            Assert.Equal(DiagnosticSeverity.Error, Assert.Single(nameClashes).Severity);
        }
        else
        {
            Assert.True(result.Success);
            Assert.Empty(nameClashes);
        }
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Code == "PLAY0982");
    }
}
#endif
