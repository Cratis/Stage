// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateChangeArtifactRenderer.given;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticEventSourceIdentityTypesRenderer.when_rendering_identity_types;

public class and_a_source_declares_identity_types : a_routed_command
{
    CSharpCompilation _compilation = null!;

    void Because()
    {
        Plan();
        _compilation = RenderedOutput.CreateCompilation(Files());
    }

    [Fact]
    void should_emit_one_companion_file() =>
        Assert.Equal("EventSources/AccountEventSource.IdentityTypes.cs", Assert.Single(_plan.Artifacts, artifact => artifact.RelativePath.EndsWith(".IdentityTypes.cs", StringComparison.Ordinal)).RelativePath);

    [Fact]
    void should_carry_the_declared_identity_types_as_bindable_assembly_metadata()
    {
        var metadataType = _compilation.GetTypeByMetadataName("System.Reflection.AssemblyMetadataAttribute");
        var attributes = _compilation.Assembly.GetAttributes()
            .Where(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, metadataType))
            .Where(attribute => attribute.ConstructorArguments[0].Value is string key && key.StartsWith("Cratis.Screenplay.", StringComparison.Ordinal))
            .ToArray();
        attributes.Select(attribute => (attribute.ConstructorArguments[0].Value as string, attribute.ConstructorArguments[1].Value as string)).ShouldEqual(
        [
            ("Cratis.Screenplay.EventSourceIdentifierType", "Account|global::InvoiceApp.Common.AccountId"),
            ("Cratis.Screenplay.StreamIdType", "Account|Transactions|global::InvoiceApp.Common.Month")
        ]);

        var companion = _compilation.SyntaxTrees.Single(tree => tree.FilePath == "EventSources/AccountEventSource.IdentityTypes.cs");
        var semanticModel = _compilation.GetSemanticModel(companion);
        foreach (var attribute in attributes)
        {
            var spelling = ((string)attribute.ConstructorArguments[1].Value!).Split('|')[^1];
            var symbol = semanticModel.GetSpeculativeTypeInfo(0, SyntaxFactory.ParseTypeName(spelling), SpeculativeBindingOption.BindAsTypeOrNamespace).Type;
            var declared = _compilation.GetTypeByMetadataName(spelling["global::".Length..]);
            Assert.NotNull(declared);
            Assert.True(SymbolEqualityComparer.Default.Equals(declared, symbol));
        }
    }

    [Fact]
    void should_leave_assembly_attributes_out_of_the_source_definition() =>
        Assert.DoesNotContain(_compilation.Assembly.GetAttributes(), attribute => attribute.ApplicationSyntaxReference?.SyntaxTree.FilePath == "EventSources/AccountEventSource.cs");

    [Fact]
    void should_compile() => _compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
}
