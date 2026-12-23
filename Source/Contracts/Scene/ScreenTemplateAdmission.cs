// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Syntax;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// Refuses a screen that applies a template and has other directives beside it. Scene cannot say that mix, and its own
/// refusal carries neither a diagnostic code nor a source location.
/// </summary>
internal sealed class ScreenTemplateAdmission : ScreenplaySyntaxWalker
{
    /// <inheritdoc/>
    public override void VisitNode(SyntaxNode node)
    {
        if (node is not ScreenSyntax { File: null } screen) return;

        var template = screen.Directives.OfType<ScreenTemplateReferenceSyntax>().FirstOrDefault();
        if (template is null) return;

        var other = screen.Directives.FirstOrDefault(directive => !ReferenceEquals(directive, template));
        if (other is null) return;

        throw new UnsupportedUiSyntax($"{Describe(other)} beside template {template.Name} in screen {screen.Name}", other.Location);
    }

    static string Describe(ScreenDirectiveSyntax directive) => directive switch
    {
        ScreenTitleSyntax => "title",
        ScreenTemplateReferenceSyntax template => $"template {template.Name}",
        _ => "directive"
    };
}
