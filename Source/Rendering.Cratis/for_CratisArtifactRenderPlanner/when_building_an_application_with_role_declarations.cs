// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_role_declarations.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

/// <summary>
/// Builds the application rendered from a model that declares roles against the pinned Arc packages, with the analyzers and warnings
/// as errors the generated project uses.
/// </summary>
public class when_building_an_application_with_role_declarations : a_generated_application
{
    string _warnings = null!;

    protected override ArtifactRenderPlan CreatePlan() => a_model_with_roles.Plan(a_model_with_roles.Compile());

    async Task Because() => _warnings = BuildWarnings(await Run(
        "roles-debug-build.log",
        "build",
        GeneratedFiles("*.slnx").Single(),
        "--configuration",
        "Debug",
        "--nologo",
        "-warnaserror",
        "-p:TreatWarningsAsErrors=true",
        "-p:CodeAnalysisTreatWarningsAsErrors=true",
        "-p:MSBuildTreatWarningsAsErrors=true",
        "-p:CratisProxiesOutputPath="));

    [Fact] void should_build_the_role_declarations_without_warnings() => _warnings.ShouldEqual(string.Empty);
    [Fact] void should_render_the_role_declarations_into_the_application() => GeneratedFileExists("GeneratedRoles/Roles.cs").ShouldBeTrue();
}
#endif
