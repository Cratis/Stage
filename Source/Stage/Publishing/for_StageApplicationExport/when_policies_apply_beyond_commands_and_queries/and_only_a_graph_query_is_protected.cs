// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Publishing.for_StageApplicationExport.when_policies_apply_beyond_commands_and_queries;

public class and_only_a_graph_query_is_protected : given.an_exportable_model_with_a_graph_query
{
    AuthenticationRequirements _authentication = null!;

    void Because() => _authentication = StageApplicationExport.Export(Request(Model(graph: "authorize Readers"))).Manifest.Authentication;

    [Fact] void should_require_sign_in() => _authentication.Required.ShouldBeTrue();
    [Fact] void should_list_the_policy() => _authentication.Policies.ShouldContainOnly("Readers");
    [Fact] void should_list_the_role() => _authentication.Roles.ShouldContainOnly("Reader");
    [Fact] void should_list_the_claim() => _authentication.Claims.ShouldContainOnly(new ClaimRequirement("access", "reader"));
}
