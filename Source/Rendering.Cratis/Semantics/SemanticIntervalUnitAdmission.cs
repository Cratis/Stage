// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Removes the clock-unit members that only an interval constraint's length unit contributes, so the renderer
/// reaches its named interval-constraint refusal (Cratis/Stage#1365). Admitted only at the exact length-unit path.
/// </summary>
internal static partial class SemanticIntervalUnitAdmission
{
    [GeneratedRegex(@"\.Constraints\[(?:0|[1-9]\d*)\]\.(?:Targets\[(?:0|[1-9]\d*)\]\.Interval\.Length|Buffer\.(?:Before|After))\.Unit$", RegexOptions.None, 1000)]
    private static partial Regex UnitPath { get; }

    internal static EsmSupportStanding Known(EsmSupportStanding standing) =>
        standing with { UnknownMembers = [.. standing.UnknownMembers.Where(member => !Admits(member))] };

    static bool Admits(SemanticUnknownMember member) =>
        member.Member.StartsWith("SemanticClockUnit.", StringComparison.Ordinal)
        && !string.IsNullOrEmpty(member.Path)
        && UnitPath.IsMatch(member.Path);
}
