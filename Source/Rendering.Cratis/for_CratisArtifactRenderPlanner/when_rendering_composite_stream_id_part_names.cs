// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_rendering_composite_stream_id_part_names : Specification
{
    ExecutableSemanticModel _compositeModel = null!;
    ExecutableSemanticModel _scalarModel = null!;
    ArtifactRenderPlan _compositePlan = null!;
    ArtifactRenderPlan _scalarPlan = null!;

    void Establish()
    {
        _compositeModel = SemanticModelSerializer.Deserialize(EventRoutesCorpus.CompositeCommandsV8.EsmBytes.AsSpan());
        _scalarModel = SemanticModelSerializer.Deserialize(EventRoutesCorpus.V8.EsmBytes.AsSpan());
    }

    void Because()
    {
        _compositePlan = Plan(_compositeModel);
        _scalarPlan = Plan(_scalarModel);
    }

    [Fact]
    void should_use_the_declared_part_names()
    {
        var account = _compositeModel.Application.EventSources.Single(source => source.Name == "Account");
        account.Streams.Single(stream => stream.Name == "Ledger").StreamIdParts.Select(part => part.Name).ShouldEqual(["project", "period"]);
    }

    [Fact]
    void should_plan()
    {
        Assert.True(_compositePlan.Success, string.Join(Environment.NewLine, _compositePlan.Diagnostics));
        Assert.True(_scalarPlan.Success, string.Join(Environment.NewLine, _scalarPlan.Diagnostics));
    }

    [Fact]
    void should_emit_the_composite_metadata_by_symbol()
    {
        var artifact = Assert.Single(_compositePlan.Artifacts, artifact => artifact.RelativePath.EndsWith(".StreamIdParts.cs", StringComparison.Ordinal));
        artifact.RelativePath.ShouldEqual("EventSources/AccountEventSource.StreamIdParts.cs");
        var attribute = Assert.Single(PartNamesMetadata(_compositePlan));
        attribute.ConstructorArguments.Select(argument => argument.Value as string).ShouldEqual(["Cratis.Screenplay.StreamIdParts", "Account|Ledger|project|period"]);
    }

    [Fact]
    void should_pass_route_arguments_in_part_order()
    {
        var code = Text(_compositePlan.Artifacts.Single(artifact => artifact.RelativePath == "M/F/S/S.cs"));
        code.ShouldContain("StreamIds.TryText(Period, out var streamIdPart1)");
        code.ShouldContain("StreamIds.Composite(StreamIds.Uuid(Project), streamIdPart1)");
    }

    [Fact]
    void should_not_emit_composite_metadata_for_the_scalar_corpus() =>
        Assert.DoesNotContain(_scalarPlan.Artifacts, artifact => artifact.RelativePath.EndsWith(".StreamIdParts.cs", StringComparison.Ordinal));

    [Fact] void should_have_no_part_names_attribute_for_the_scalar_corpus() => PartNamesMetadata(_scalarPlan).ShouldBeEmpty();

    static IEnumerable<AttributeData> PartNamesMetadata(ArtifactRenderPlan plan)
    {
        var compilation = RenderedOutput.CreateCompilation(plan.Artifacts
            .Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs" && !artifact.RelativePath.StartsWith("Frontend/", StringComparison.Ordinal))
            .Select(artifact => new RenderedFile(artifact.RelativePath, Text(artifact))));
        return compilation.Assembly.GetAttributes().Where(attribute =>
            attribute.AttributeClass?.ToDisplayString() == "System.Reflection.AssemblyMetadataAttribute" &&
            string.Equals(attribute.ConstructorArguments[0].Value as string, "Cratis.Screenplay.StreamIdParts", StringComparison.Ordinal));
    }

    static ArtifactRenderPlan Plan(ExecutableSemanticModel model) =>
        CratisRendering.Plan(model, SemanticExecutionPlan.Compile(model).Plan, new(ArtifactRenderScopeKind.Application, model.Application.Id), new("V8", "V8"));

    static string Text(PlannedArtifact artifact) => Encoding.UTF8.GetString(artifact.Bytes.AsSpan());
}
