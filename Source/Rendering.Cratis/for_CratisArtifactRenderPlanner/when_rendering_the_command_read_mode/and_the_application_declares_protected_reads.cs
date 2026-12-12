// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_the_command_read_mode;

public class and_the_application_declares_protected_reads : Specification
{
    ExecutableSemanticModel _model = null!;
    ArtifactRenderPlan _plan = null!;
    RenderedFile[] _files = [];

    void Establish() => _model = SemanticModelSerializer.Deserialize(EsmGoldenVectors.Get(38).Bytes.AsSpan());

    void Because()
    {
        _plan = invoice_model.Plan(_model);
        _files =
        [
            .. _plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs" && !artifact.RelativePath.StartsWith("Frontend/", StringComparison.Ordinal))
                .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan())))
        ];
    }

    [Fact] void should_use_a_model_that_declares_protected_reads() => _model.Application.CommandReadMode.ShouldEqual(SemanticCommandReadMode.Protected);
    [Fact] void should_plan() => Assert.True(_plan.Success, string.Join(Environment.NewLine, _plan.Diagnostics));
    [Fact] void should_emit_the_read_mode_once() => Assert.Single(_plan.Artifacts, artifact => artifact.RelativePath == CommandReadModeRendering.Path);
    [Fact] void should_compile_the_rendered_application() => RenderedOutput.Errors(_files).ShouldBeEmpty();

    [Fact]
    void should_carry_the_read_mode_as_assembly_metadata()
    {
        var compilation = RenderedOutput.CreateCompilation(_files);
        var attribute = Assert.Single(compilation.Assembly.GetAttributes(), attribute =>
            attribute.AttributeClass?.ToDisplayString() == "System.Reflection.AssemblyMetadataAttribute" &&
            string.Equals(attribute.ConstructorArguments.FirstOrDefault().Value as string, CommandReadModeRendering.MetadataKey, StringComparison.Ordinal));
        attribute.ConstructorArguments.Select(argument => argument.Value as string).ShouldEqual(["Cratis.Screenplay.CommandReadMode", "protected"]);
    }
}
