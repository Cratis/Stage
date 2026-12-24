// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Syntax;

namespace Cratis.Stage.Contracts.Screenplay;

/// <summary>
/// Refuses the Time primitive before a legacy path can lose its type or precision.
/// </summary>
public sealed class TimeSyntaxAdmission : ScreenplaySyntaxWalker
{
    /// <summary>
    /// The code for the Time primitive reaching a legacy syntax path.
    /// </summary>
    public const string Code = "STAGE-ESM-016";

    /// <inheritdoc/>
    public override void VisitApplication(ApplicationSyntax syntax)
    {
        // Match Screenplay's primitive name resolution: public event imports do not claim type names.
        var declaresTime = syntax.Concepts.Any(concept => IsTime(concept.Name)) ||
            (syntax.Types ?? []).Any(type => IsTime(type.Name));
        var importsTime = syntax.Imports.Any(import => import.Origin is null && IsTime(import.Name));
        if (!declaresTime && !importsTime)
        {
            base.VisitApplication(syntax);
        }
    }

    /// <inheritdoc/>
    public override void VisitNode(SyntaxNode node)
    {
        var usesTime = node switch
        {
            TypeRefSyntax type => IsTime(type.Name),
            ConceptSyntax concept => IsTime(concept.Type),
            PolicyInputSyntax input => IsTime(input.Type),
            _ => false
        };
        if (usesTime)
        {
            throw new InvalidEventModel(
                node.Location.Path ?? "<source>",
                [$"{Code}: Stage does not support the Time primitive (ESM v86) at {node.Location}; storage would drop fractional digits."]);
        }
    }

    static bool IsTime(string name) => string.Equals(name, "Time", StringComparison.Ordinal);
}
