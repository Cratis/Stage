// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Syntax;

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
        if (syntax.Comparison.Left == $"$identity.{UserName}")
        {
            throw Refusal(syntax.Location);
        }

        base.VisitStateCondition(syntax);
    }

    /// <inheritdoc/>
    public override void VisitIdentityExpression(IdentityExpressionSyntax syntax)
    {
        if (_inPolicyCondition && string.Equals(syntax.Path, UserName, StringComparison.Ordinal))
        {
            throw Refusal(syntax.Location);
        }

        base.VisitIdentityExpression(syntax);
    }

    static InvalidEventModel Refusal(SourceLocation location) =>
        new(
            location.Path ?? "<source>",
            [$"{Code}: Stage does not support $identity.userName in a policy condition yet (Cratis/Stage#1547), used at {location}."]);
}
