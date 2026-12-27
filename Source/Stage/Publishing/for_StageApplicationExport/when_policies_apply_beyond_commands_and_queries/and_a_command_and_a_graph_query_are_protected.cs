// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Publishing.for_StageApplicationExport.when_policies_apply_beyond_commands_and_queries;

public class and_a_command_and_a_graph_query_are_protected : given.an_exportable_model_with_a_graph_query
{
    AuthenticationRequirements _authentication = null!;

    void Because() => _authentication = StageApplicationExport.Export(Request(Model(command: "authorize Members", graph: "authorize Readers"))).Manifest.Authentication;

    [Fact] void should_list_both_policies() => _authentication.Policies.ShouldContainOnly("Members", "Readers");
    [Fact] void should_list_both_roles() => _authentication.Roles.ShouldContainOnly("Member", "Reader");
    [Fact] void should_list_the_claim() => _authentication.Claims.ShouldContainOnly(new ClaimRequirement("access", "reader"));
}
