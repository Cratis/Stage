// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_the_command_read_mode;

public class and_the_application_uses_the_default_read_mode : Specification
{
    ExecutableSemanticModel _protectedModel = null!;
    ExecutableSemanticModel _defaultModel = null!;
    ArtifactRenderPlan _protectedPlan = null!;
    ArtifactRenderPlan _defaultPlan = null!;

    void Establish()
    {
        _protectedModel = SemanticModelSerializer.Deserialize(EsmGoldenVectors.Get(38).Bytes.AsSpan());
        _defaultModel = ExecutableSemanticModel.Create(
            _protectedModel.LanguageVersion,
            _protectedModel.SemanticVersion,
            _protectedModel.Application with { CommandReadMode = null });
    }

    void Because()
    {
        _protectedPlan = invoice_model.Plan(_protectedModel);
        _defaultPlan = invoice_model.Plan(_defaultModel);
    }

    [Fact]
    void should_plan()
    {
        Assert.True(_protectedPlan.Success, string.Join(Environment.NewLine, _protectedPlan.Diagnostics));
        Assert.True(_defaultPlan.Success, string.Join(Environment.NewLine, _defaultPlan.Diagnostics));
    }

    [Fact] void should_not_emit_the_read_mode() => _defaultPlan.Artifacts.ShouldNotContain(artifact => artifact.RelativePath.EndsWith("CommandReadMode.cs", StringComparison.Ordinal));

    [Fact]
    void should_keep_every_other_artifact_identical() => _defaultPlan.Artifacts.Select(artifact => (artifact.RelativePath, artifact.Sha256)).ShouldEqual(
        _protectedPlan.Artifacts.Where(artifact => artifact.RelativePath != CommandReadModeRendering.Path).Select(artifact => (artifact.RelativePath, artifact.Sha256)));
}
