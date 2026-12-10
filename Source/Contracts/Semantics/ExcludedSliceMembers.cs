// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Semantics;

internal static class ExcludedSliceMembers
{
    internal static HashSet<(string Address, SemanticId? ParentId)> Slices(IEnumerable<SemanticExclusion> exclusions) =>
        [.. exclusions.Where(exclusion => exclusion.Kind == SemanticExclusionKind.Slice)
            .Select(exclusion => (exclusion.Address, exclusion.ParentId))];

    internal static bool Contains(HashSet<(string Address, SemanticId? ParentId)> slices, SemanticIdentityCatalog catalog, SemanticAddress member)
    {
        if (slices.Count == 0) return false;
        var parts = member.Parts;
        var feature = SemanticAddress.ForFeature(catalog.Application, parts[1].Key, [.. parts.Skip(2).SkipLast(2).Select(part => part.Key)]);
        var slicePath = string.Join('/', parts.Skip(1).SkipLast(1).Select(part => part.Key));
        return slices.Contains((slicePath, catalog.ResolveSemantic(feature)));
    }
}
