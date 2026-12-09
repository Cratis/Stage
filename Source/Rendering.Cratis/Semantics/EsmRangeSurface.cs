// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

internal static class EsmRangeSurface
{
    internal static ImmutableHashSet<string> Gated { get; } = SemanticSurfaceLedger.Entries
        .Where(entry => entry.Value.Kind == SemanticSurfaceDispositionKind.Rejected && entry.Value.Detail == "STAGE-ESM-016")
        .Select(entry => entry.Key).ToImmutableHashSet(StringComparer.Ordinal);

    internal static ImmutableDictionary<string, SemanticSurfaceDisposition> Known { get; } = SemanticSurfaceLedger.Entries
        .Where(entry => !Gated.Contains(entry.Key)).ToImmutableDictionary(StringComparer.Ordinal);

    internal static string RefusalReason(SemanticUnknownMember member) => member.Member switch
    {
        "SemanticDecisionRead.Message" => $"Authored protected-read refusal messages are not supported (Cratis/Stage#1291). ESM member {member.Member} at {member.Path}.",
        "SemanticScreenData.Filters" => $"Fixed screen data filters are refused until the Stage frontend applies them (Cratis/Stage#1295). ESM member {member.Member} at {member.Path}.",
        _ => $"Unaudited ESM member {member.Member} at {member.Path}."
    };

    internal static bool UsesMembership(SemanticCondition? condition, SemanticReadModel? readModel) => condition switch
    {
        SemanticLogicalCondition logical => UsesMembership(logical.Left, readModel) || UsesMembership(logical.Right, readModel),
        SemanticComparison comparison => comparison.Left.Member is not null ||
            readModel?.Properties.Any(property => property.Id == comparison.Left.Property && property.Type.IsCollection) is true,
        _ => false
    };

    internal static SemanticUnknownMemberScope Scope(IReadOnlySet<SemanticId> owners, IReadOnlySet<SemanticId> excluded) => new(owners, excluded, Gated);
}
