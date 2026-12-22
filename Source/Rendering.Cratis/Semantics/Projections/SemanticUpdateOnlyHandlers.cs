// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Projections;

/// <summary>
/// Checks the shapes that can carry Chronicle's root From update-only flag.
/// </summary>
internal static class SemanticUpdateOnlyHandlers
{
    internal static string? RootRejection(SemanticProjection projection)
    {
        if (projection.Scope is not { } root) return null;
        if (BelowRoot(root, scope => scope.From.Any(from => from.UpdateOnly)))
        {
            return "An update-only From handler must be at the root, not in a child or nested scope.";
        }

        var contracts = root.From.Where(from => from.UpdateOnly).Select(from => from.EventContract).ToHashSet();
        if (contracts.Count == 0) return null;
        if (root.From.Any(from => from.UpdateOnly && from.ParentKey is not null))
        {
            return "An update-only From handler cannot specify a parent key.";
        }

        bool SharesJoinEvent(SemanticProjectionScope scope) =>
            scope.Joins.Any(join => contracts.Contains(join.EventContract)) ||
            scope.JoinRemovals.Any(removal => contracts.Contains(removal.EventContract));

        return SharesJoinEvent(root) || BelowRoot(root, SharesJoinEvent)
            ? "An update-only From handler cannot share an event with a join or join removal in the same projection."
            : null;
    }

    static bool BelowRoot(SemanticProjectionScope scope, Func<SemanticProjectionScope, bool> matches) =>
        scope.Children.Select(child => child.Scope).Concat(scope.Nested.Select(nested => nested.Scope))
            .Any(child => matches(child) || BelowRoot(child, matches));
}
