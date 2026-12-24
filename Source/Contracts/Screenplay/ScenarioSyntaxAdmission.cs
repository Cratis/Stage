// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Syntax;
using Cratis.Screenplay.Syntax.Specifications;

namespace Cratis.Stage.Contracts.Screenplay;

/// <summary>
/// Refuses a scenario before a legacy path can silently drop it.
/// </summary>
public sealed class ScenarioSyntaxAdmission : ScreenplaySyntaxWalker
{
    /// <summary>
    /// The code for a scenario reaching a legacy syntax path.
    /// </summary>
    public const string Code = "STAGE-ESM-016";

    /// <inheritdoc/>
    public override void VisitScenario(ScenarioSyntax syntax) =>
        throw new InvalidEventModel(
            syntax.Location.Path ?? "<source>",
            [$"{Code}: Stage does not support scenarios; scenario '{syntax.Name}' at {syntax.Location} is an authoring preview that would be dropped."]);
}
