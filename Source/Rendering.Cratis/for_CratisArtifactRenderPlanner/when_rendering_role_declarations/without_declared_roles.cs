// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_role_declarations.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_role_declarations;

public class without_declared_roles : Specification
{
    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = a_model_with_roles.Plan(a_model_with_roles.Compile(a_model_with_roles.Production));

    [Fact] void should_render_successfully() => Assert.True(_plan.Success, string.Join("; ", _plan.Diagnostics));
    [Fact] void should_declare_no_role() => _plan.Artifacts.ShouldEachConformTo(artifact => !artifact.RelativePath.StartsWith("GeneratedRoles/", StringComparison.Ordinal));
}
#endif
