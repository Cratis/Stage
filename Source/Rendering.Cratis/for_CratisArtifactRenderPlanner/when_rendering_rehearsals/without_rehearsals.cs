// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_rehearsals.given;
using Cratis.Stage.Rendering.Cratis.Realization;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_rehearsals;

public class without_rehearsals : Specification
{
    SemanticCompilation _compilation = null!;
    ArtifactRenderProfile _profile = null!;
    ArtifactRenderProfile _withRehearsals = null!;
    ArtifactRenderPlan _plan = null!;

    void Establish()
    {
        _compilation = a_model_with_rehearsals.Compile(a_model_with_rehearsals.Production);
        _profile = a_model_with_rehearsals.Profile(_compilation);
    }

    void Because()
    {
        _withRehearsals = CratisRendering.WithRehearsals(_profile, RealizedRehearsals.None);
        _plan = a_model_with_rehearsals.Plan(_compilation, _withRehearsals);
    }

    [Fact] void should_keep_the_profile_inputs() => Assert.Equal(_profile.Inputs, _withRehearsals.Inputs);
    [Fact] void should_carry_no_rehearsal_input() => _withRehearsals.Inputs.ShouldEachConformTo(input => input.Name != RehearsalsInput.Name);
    [Fact] void should_render_no_registration() => a_model_with_rehearsals.Text(_plan, "GeneratedRehearsals/Registration.cs").ShouldBeNull();
    [Fact] void should_leave_the_arc_builder_alone() => (a_model_with_rehearsals.Text(_plan, "Program.cs") ?? string.Empty).ShouldContain("configureArcBuilder: arc => arc.WithMongoDB(),");
    [Fact] void should_bind_no_rehearsal_configuration() => (a_model_with_rehearsals.Text(_plan, "appsettings.json") ?? string.Empty).ShouldNotContain("\"rehearsals\"");
}
#endif
