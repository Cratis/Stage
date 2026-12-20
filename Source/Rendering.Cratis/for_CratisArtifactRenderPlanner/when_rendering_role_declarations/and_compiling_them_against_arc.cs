// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using Cratis.Arc.Authorization;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_role_declarations.given;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_role_declarations;

/// <summary>
/// Compiles the generated declarations against the pinned Arc and reads them back the way Arc's authorization manifest does.
/// </summary>
public class and_compiling_them_against_arc : Specification
{
    static readonly MetadataReference[] References = [.. ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty)
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(path => MetadataReference.CreateFromFile(path))];

    Diagnostic[] _diagnostics = [];
    RoleDeclaration[] _declarations = [];

    void Because()
    {
        var source = a_model_with_roles.Text(a_model_with_roles.Plan(a_model_with_roles.Compile()), "GeneratedRoles/Roles.cs")!;
        var compilation = CSharpCompilation.Create(
            "GeneratedRoles",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        var emitted = compilation.Emit(image);
        _diagnostics = [.. emitted.Diagnostics.Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)];
        if (emitted.Success)
        {
            _declarations = [.. Assembly.Load(image.ToArray()).GetCustomAttributes<DeclareRoleAttribute>().Select(attribute => attribute.ToDeclaration())];
        }
    }

    [Fact] void should_compile_without_warnings() => _diagnostics.ShouldBeEmpty();

    [Fact]
    void should_declare_the_roles_of_the_model() => _declarations.OrderBy(declaration => declaration.Name, StringComparer.Ordinal).ShouldContainOnly(
        new RoleDeclaration("Maintainer", "Runs the organization's workspace", ["Member", "cratis-identity:access-administrator"]),
        new RoleDeclaration("Member"),
        new RoleDeclaration("Operator", "Keeps the service running", ["Maintainer"], OperatorOnly: true));
}
#endif
