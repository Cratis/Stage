// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Publishing.for_StageApplicationExport;

public class when_policies_apply_beyond_commands_and_queries : given.an_exportable_model
{
    const string Policies = """
        policy Members
          require role "Member"
        policy Readers
          require role "Reader" or claim "access" matches "reader"

        """;

    [Fact]
    void should_list_what_a_graph_query_requires_when_nothing_else_is_protected()
    {
        var authentication = Export(command: string.Empty, graph: "authorize Readers");
        authentication.Required.ShouldBeTrue();
        authentication.Policies.ShouldContainOnly("Readers");
        authentication.Roles.ShouldContainOnly("Reader");
        authentication.Claims.ShouldContainOnly(new ClaimRequirement("access", "reader"));
    }

    [Fact]
    void should_list_what_both_a_command_and_a_graph_query_require()
    {
        var authentication = Export(command: "authorize Members", graph: "authorize Readers");
        authentication.Policies.ShouldContainOnly("Members", "Readers");
        authentication.Roles.ShouldContainOnly("Member", "Reader");
    }

    [Fact]
    void should_list_what_a_narrowing_policy_requires()
    {
        var authentication = Export(command: "authorize Members", narrow: "narrow Readers");
        authentication.Policies.ShouldContainOnly("Members", "Readers");
        authentication.Roles.ShouldContainOnly("Member", "Reader");
        authentication.Claims.ShouldContainOnly(new ClaimRequirement("access", "reader"));
    }

    // Narrowing removes rows. It does not refuse a caller who is not signed in.
    [Fact]
    void should_refuse_a_model_that_only_narrows() =>
        Assert.Throws<StageExportRefused>(() => Export(command: string.Empty, narrow: "narrow Readers")).Message.ShouldContain("no authentication policy");

    AuthenticationRequirements Export(string command, string graph = "", string narrow = "") =>
        StageApplicationExport.Export(Request($$"""
            concept PersonId : Uuid
            {{Policies}}
            module Shop
              feature People
                slice StateChange RegisterPerson
                  command RegisterPerson
                    personId PersonId generated identifier
                    name String
                    {{command}}
                    produces event PersonRegistered
                      name String = name
                    returns personId
                slice StateView PeopleList
                  graph People
                    node Person
                      personId PersonId key
                      name String
                  readmodel PersonRow
                    personId PersonId key
                    name String
                  projection BuildPersonRow => PersonRow
                    from PersonRegistered
                      personId = $eventSourceId
                      name = name
                  query AllPeople => PersonRow[]
                    {{narrow}}
                  query PeopleInGraph => PersonRow[] graph People
                    {{graph}}
                    match person:Person
                    return
                      personId = person.personId
                      name = person.name
            """)).Manifest.Authentication;
}
