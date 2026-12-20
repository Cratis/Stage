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
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_rendering_event_source_identity_types : Specification
{
    const string CompanionPath = "EventSources/AccountEventSource.IdentityTypes.cs";
    static readonly string[] _keys = ["Cratis.Screenplay.EventSourceIdentifierType", "Cratis.Screenplay.StreamIdType", "Cratis.Screenplay.StreamIdPartTypes"];

    [Theory]
    [InlineData("scalar", "V8", "EventSourceIdentifierType=StoredAccount|string", "StreamIdType=StoredAccount|Notes|string", "StreamIdType=StoredAccount|StoredLedger|global::V8.Common.Key", "StreamIdType=StoredAccount|UUIDs|global::System.Guid")]
    [InlineData("composite-commands", "V8", "EventSourceIdentifierType=Account|string", "StreamIdPartTypes=Account|Ledger|global::System.Guid|string")]
    [InlineData("composites", "V8", "EventSourceIdentifierType=Account|string", "StreamIdPartTypes=Account|Ledger|global::System.Guid|string")]
    [InlineData("production-routes", "V10", "EventSourceIdentifierType=Account|string", "StreamIdType=Account|Base|string", "StreamIdType=Account|Notes|string", "StreamIdPartTypes=Account|Periods|global::System.Guid|string")]
    [InlineData("specifications", "V8", "EventSourceIdentifierType=Account|string", "StreamIdType=Account|Notes|string")]
    public void should_render_and_compile_the_declared_identity_types(string vector, string root, params string[] expected)
    {
        var model = Load(vector switch
        {
            "scalar" => EventRoutesCorpus.V8,
            "composite-commands" => EventRoutesCorpus.CompositeCommandsV8,
            "composites" => EventRoutesCorpus.CompositesV8,
            "production-routes" => EventRoutesCorpus.ProductionRoutesV10,
            "specifications" => EventRoutesCorpus.SpecificationsV8,
            _ => throw new ArgumentException("Unknown event routes vector.", nameof(vector))
        });
        var plan = Plan(model, root);
        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        Assert.Equal(CompanionPath, Assert.Single(plan.Artifacts, artifact => artifact.RelativePath.EndsWith(".IdentityTypes.cs", StringComparison.Ordinal)).RelativePath);

        var compilation = Compile(plan);
        Assert.Empty(compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        IdentityTypes(compilation).ShouldEqual(expected.Select(attribute => $"Cratis.Screenplay.{attribute}"));
    }

    [Fact]
    void should_use_a_production_routes_vector_with_scalar_composite_and_unkeyed_streams()
    {
        var account = Load(EventRoutesCorpus.ProductionRoutesV10).Application.EventSources.Single(source => source.Name == "Account");
        var text = SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.Text);
        account.IdentifierType.ShouldEqual(text);
        account.Streams.Select(stream => stream.Name).ShouldContainOnly(["Base", "Notes", "Periods", "Archive"]);
        account.Streams.Single(stream => stream.Name == "Base").StreamIdType.ShouldEqual(text);
        account.Streams.Single(stream => stream.Name == "Notes").StreamIdType.ShouldEqual(text);
        account.Streams.Single(stream => stream.Name == "Periods").StreamIdParts.Select(part => part.Type).ShouldEqual([SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.Uuid), text]);
        var archive = account.Streams.Single(stream => stream.Name == "Archive");
        archive.StreamIdType.ShouldBeNull();
        archive.StreamIdParts.ShouldBeEmpty();
    }

    [Fact]
    void should_bind_the_stored_ledger_type_to_the_rendered_concept()
    {
        var compilation = Compile(Plan(Load(EventRoutesCorpus.V8), "V8"));
        var ledger = IdentityTypes(compilation).Single(attribute => attribute.StartsWith("Cratis.Screenplay.StreamIdType=StoredAccount|StoredLedger|", StringComparison.Ordinal));
        var spelling = ledger.Split('|')[^1];
        var companion = compilation.SyntaxTrees.Single(tree => tree.FilePath == CompanionPath);
        var symbol = compilation.GetSemanticModel(companion).GetSpeculativeTypeInfo(0, SyntaxFactory.ParseTypeName(spelling), SpeculativeBindingOption.BindAsTypeOrNamespace).Type;
        var concept = compilation.GetTypeByMetadataName("V8.Common.Key");
        Assert.NotNull(concept);
        Assert.True(SymbolEqualityComparer.Default.Equals(concept, symbol));
    }

    static IEnumerable<string> IdentityTypes(CSharpCompilation compilation)
    {
        var metadataType = compilation.GetTypeByMetadataName("System.Reflection.AssemblyMetadataAttribute");
        return compilation.Assembly.GetAttributes().Where(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, metadataType) &&
                _keys.Contains(attribute.ConstructorArguments[0].Value as string, StringComparer.Ordinal))
            .Select(attribute => $"{attribute.ConstructorArguments[0].Value}={attribute.ConstructorArguments[1].Value}");
    }

    static CSharpCompilation Compile(ArtifactRenderPlan plan) => RenderedOutput.CreateCompilation(plan.Artifacts
        .Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs" && !artifact.RelativePath.StartsWith("Frontend/", StringComparison.Ordinal))
        .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))));

    static ExecutableSemanticModel Load(CanonicalCorpusVector vector) => SemanticModelSerializer.Deserialize(vector.EsmBytes.AsSpan());

    static ArtifactRenderPlan Plan(ExecutableSemanticModel model, string root) =>
        CratisRendering.Plan(model, SemanticExecutionPlan.Compile(model).Plan, new(ArtifactRenderScopeKind.Application, model.Application.Id), new(root, root));
}
