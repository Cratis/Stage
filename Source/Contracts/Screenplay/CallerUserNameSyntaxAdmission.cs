// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Syntax;
using Cratis.Screenplay.Syntax.Projections;

namespace Cratis.Stage.Contracts.Screenplay;

/// <summary>
/// Refuses a policy that compares with the caller's user name before a legacy path can ignore it.
/// </summary>
public sealed class CallerUserNameSyntaxAdmission : ScreenplaySyntaxWalker
{
    /// <summary>
    /// The code for the caller's user name reaching a legacy syntax path.
    /// </summary>
    public const string Code = "STAGE-ESM-016";

    const string UserName = "userName";

    // The language names the caller's user name in more than one way, and each is its own kind of expression.
    static readonly string[] _contextPaths = [$"identity.{UserName}", $"causedBy.{UserName}"];
    static readonly string[] _spellings = [$"$identity.{UserName}", $"$causedBy.{UserName}", $"$context.identity.{UserName}", $"$context.causedBy.{UserName}"];

    bool _inPolicyCondition;

    /// <inheritdoc/>
    public override void VisitPolicyCondition(PolicyConditionSyntax syntax)
    {
        var outer = _inPolicyCondition;
        _inPolicyCondition = true;
        base.VisitPolicyCondition(syntax);
        _inPolicyCondition = outer;
    }

    /// <inheritdoc/>
    public override void VisitStateCondition(StateConditionSyntax syntax)
    {
        // A left side the parser keeps as text is never visited as an expression.
        if (_spellings.Contains(syntax.Comparison.Left, StringComparer.Ordinal))
        {
            throw Refusal(syntax.Location);
        }

        base.VisitStateCondition(syntax);
    }

    /// <inheritdoc/>
    public override void VisitIdentityExpression(IdentityExpressionSyntax syntax)
    {
        RefuseInPolicy(string.Equals(syntax.Path, UserName, StringComparison.Ordinal), syntax.Location);
        base.VisitIdentityExpression(syntax);
    }

    /// <inheritdoc/>
    public override void VisitCausedByExpression(CausedByExpressionSyntax syntax)
    {
        RefuseInPolicy(string.Equals(syntax.Property, UserName, StringComparison.Ordinal), syntax.Location);
        base.VisitCausedByExpression(syntax);
    }

    /// <inheritdoc/>
    public override void VisitContextExpression(ContextExpressionSyntax syntax)
    {
        RefuseInPolicy(_contextPaths.Contains(syntax.Path, StringComparer.Ordinal), syntax.Location);
        base.VisitContextExpression(syntax);
    }

    /// <inheritdoc/>
    public override void VisitRawExpression(RawExpressionSyntax syntax)
    {
        // The parser keeps '$causedBy.userName' as raw text outside a projection.
        RefuseInPolicy(_spellings.Contains(syntax.Text, StringComparer.Ordinal), syntax.Location);
        base.VisitRawExpression(syntax);
    }

    static InvalidEventModel Refusal(SourceLocation location) =>
        new(
            location.Path ?? "<source>",
            [$"{Code}: The legacy eventmodel path cannot evaluate $identity.userName in a policy condition; use the semantic engine, used at {location}."]);

    void RefuseInPolicy(bool isUserName, SourceLocation location)
    {
        if (_inPolicyCondition && isUserName)
        {
            throw Refusal(location);
        }
    }
}
