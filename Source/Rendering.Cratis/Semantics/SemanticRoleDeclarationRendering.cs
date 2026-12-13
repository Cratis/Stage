// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders the roles a model declares (ESM v78) as Arc role declarations, so the application's authorization manifest lists them.
/// </summary>
/// <remarks>
/// Each <c language="text">role</c> becomes one <c language="csharp">[assembly: DeclareRole]</c> with its description, the roles it
/// carries in declaration order and whether only the operator may assign it. Members at their Arc default are omitted. Roles are
/// ordered by name, so the bytes do not depend on the order the declarations were written in or read back from ESM. A model that
/// declares no role gets no file.
/// </remarks>
internal static class SemanticRoleDeclarationRendering
{
    /// <summary>
    /// The path of the generated declarations, relative to the backend project.
    /// </summary>
    internal static readonly string RelativePath = Path.Combine("GeneratedRoles", "Roles.cs");

    /// <summary>
    /// Renders the role declarations of the application.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <returns>The generated file, or <see langword="null"/> when the model declares no role.</returns>
    internal static RenderedFile? Render(SemanticApplicationContext context)
    {
        var roles = context.Application.Roles.IsDefaultOrEmpty ? [] : context.Application.Roles.OrderBy(role => role.Name, StringComparer.Ordinal).ToArray();
        if (roles.Length == 0) return null;

        var builder = new CSharpCodeBuilder()
            .Line("// The roles the Screenplay application declares. Arc lists them in its authorization manifest, so a role manager")
            .Line("// offers exactly these roles.");
        foreach (var role in roles)
        {
            builder.Line($"[assembly: global::Cratis.Arc.Authorization.DeclareRole({Arguments(role)})]");
        }

        return new(RelativePath, builder.ToString()) { Sources = [context.Application.Id] };
    }

    static string Arguments(SemanticRole role)
    {
        var arguments = new List<string> { CSharpCodeBuilder.StringLiteral(role.Name) };
        if (!string.IsNullOrEmpty(role.Description)) arguments.Add($"Description = {CSharpCodeBuilder.StringLiteral(role.Description)}");
        if (!role.Carries.IsDefaultOrEmpty) arguments.Add($"Carries = [{string.Join(", ", role.Carries.Select(CSharpCodeBuilder.StringLiteral))}]");
        if (role.OperatorOnly) arguments.Add("OperatorOnly = true");
        return string.Join(", ", arguments);
    }
}
