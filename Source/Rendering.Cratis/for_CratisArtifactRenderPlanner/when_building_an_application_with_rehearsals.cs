// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_rehearsals.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

/// <summary>
/// Builds the application rendered from a model that declares rehearsals against the pinned Arc packages, with the customization that opts
/// a rehearsal into merging, as <c language="text">Samples/Rehearsals/Customizations/Rehearsals.cs</c> shows it.
/// </summary>
/// <remarks>
/// The model's Staging rehearsal uses every access gate - <c language="text">available for</c>, <c language="text">authorize</c> and
/// <c language="text">overrides</c> with its own gate and policy - so the build compiles them against Arc's rehearsal builder.
/// </remarks>
public class when_building_an_application_with_rehearsals : a_generated_application
{
    const string Customization = """
        using Cratis.Arc.Rehearsals;

        namespace Partners.GeneratedRehearsals;

        public static partial class Registration
        {
            static partial void Configure(string name, RehearsalBuilder rehearsal)
            {
                if (name == "Staging")
                {
                    rehearsal.Chronicle(chronicle => chronicle.AllowMerge());
                }
            }
        }
        """;

    string _warnings = null!;

    protected override ArtifactRenderPlan CreatePlan()
    {
        var compilation = a_model_with_rehearsals.Compile();
        return a_model_with_rehearsals.Plan(compilation, a_model_with_rehearsals.Profile(compilation));
    }

    async Task Because()
    {
        AddGeneratedHostSupport("Rehearsals.cs", Customization);
        _warnings = BuildWarnings(await Run(
            "rehearsals-debug-build.log",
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
    }

    [Fact] void should_build_the_rehearsal_registration_and_its_customization_without_warnings() => _warnings.ShouldEqual(string.Empty);
}
#endif
