// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_role_declarations.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_role_declarations;

public class with_declared_roles : Specification
{
    const string Expected = """
        // The roles the Screenplay application declares. Arc lists them in its authorization manifest, so a role manager
        // offers exactly these roles.
        [assembly: global::Cratis.Arc.Authorization.DeclareRole("Maintainer", Description = "Runs the organization's workspace", Carries = ["Member", "cratis-identity:access-administrator"])]
        [assembly: global::Cratis.Arc.Authorization.DeclareRole("Member")]
        [assembly: global::Cratis.Arc.Authorization.DeclareRole("Operator", Description = "Keeps the service running", Carries = ["Maintainer"], OperatorOnly = true)]

        """;

    SemanticCompilation _compilation = null!;
    ArtifactRenderPlan _plan = null!;
    ArtifactRenderPlan _replanned = null!;

    void Establish() => _compilation = a_model_with_roles.Compile();

    void Because()
    {
        _plan = a_model_with_roles.Plan(_compilation);
        _replanned = a_model_with_roles.Plan(_compilation);
    }

    [Fact] void should_render_successfully() => Assert.True(_plan.Success, string.Join("; ", _plan.Diagnostics));
    [Fact] void should_declare_every_role_through_arc_ordered_by_name() => a_model_with_roles.Text(_plan, "GeneratedRoles/Roles.cs").ShouldEqual(Expected);
    [Fact] void should_render_the_same_bytes_every_time() => a_model_with_roles.Text(_replanned, "GeneratedRoles/Roles.cs").ShouldEqual(a_model_with_roles.Text(_plan, "GeneratedRoles/Roles.cs"));
}
#endif
