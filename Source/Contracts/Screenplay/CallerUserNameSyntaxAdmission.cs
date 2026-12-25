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

    /// <inheritdoc/>
    public override void VisitStateCondition(StateConditionSyntax syntax)
    {
        if (syntax.Comparison.Right is IdentityExpressionSyntax { Path: UserName } ||
            syntax.Comparison.LeftExpression is IdentityExpressionSyntax { Path: UserName } ||
            syntax.Comparison.Left == $"$identity.{UserName}")
        {
            throw new InvalidEventModel(
                syntax.Location.Path ?? "<source>",
                [$"{Code}: Stage does not support $identity.userName in a policy condition yet (Cratis/Stage#1547), used at {syntax.Location}."]);
        }

        base.VisitStateCondition(syntax);
    }
}
