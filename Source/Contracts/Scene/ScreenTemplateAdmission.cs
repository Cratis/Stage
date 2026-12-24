// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Syntax;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// Refuses a screen that applies a template and has anything but one title beside it. Scene cannot say that mix, and its own
/// refusal carries no diagnostic code.
/// </summary>
internal sealed class ScreenTemplateAdmission : ScreenplaySyntaxWalker
{
    /// <inheritdoc/>
    public override void VisitNode(SyntaxNode node)
    {
        if (node is not ScreenSyntax { File: null } screen) return;

        var template = screen.Directives.OfType<ScreenTemplateReferenceSyntax>().FirstOrDefault();
        if (template is null) return;

        var title = screen.Directives.OfType<ScreenTitleSyntax>().FirstOrDefault();
        var other = screen.Directives.FirstOrDefault(directive => !ReferenceEquals(directive, template) && !ReferenceEquals(directive, title));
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
