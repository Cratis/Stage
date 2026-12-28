// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis;

/// <summary>Attributes planned artifacts to the slice, specification or shared output that claims their path.</summary>
sealed class CratisArtifactPathClaims
{
    readonly SemanticApplicationContext _context;
    readonly Dictionary<SemanticId, LocatedSemanticSlice> _slices;
    readonly HashSet<SemanticId> _shared;

    /// <summary>Indexes the owners an artifact can name as its source.</summary>
    /// <param name="context">The application the artifacts were rendered from.</param>
    internal CratisArtifactPathClaims(SemanticApplicationContext context)
    {
        _context = context;
        _slices = context.AllSlices
            .SelectMany(located => SemanticOwnerScopedDegradation.SliceConstructs(located.Slice).Append(located.Slice.Id).Select(id => (Id: id, Located: located)))
            .DistinctBy(entry => entry.Id).ToDictionary(entry => entry.Id, entry => entry.Located);
        _shared =
        [
            context.Application.Id,
            .. context.AllSlices.SelectMany(located => located.FeaturePath.Select(feature => feature.Id).Append(located.Module.Id)),
            .. context.Concepts.Keys,
            .. context.Types.Keys,
            .. context.Application.EventSources.SelectMany(source => source.Streams.Select(stream => stream.Id).Append(source.Id))
        ];
    }

    internal static string Describe(LocatedSemanticSlice located) => $"slice '{string.Join('.', located.Path)}'";

    /// <summary>Finds what claims the path of an artifact.</summary>
    /// <param name="artifact">The planned artifact.</param>
    /// <returns>The claim, which is <see cref="PathClaimKind.Unknown"/> when the sources do not prove one owner.</returns>
    internal PathClaim For(PlannedArtifact artifact)
    {
        if (!artifact.Sources.IsDefaultOrEmpty && artifact.Sources.All(_shared.Contains)) return new(PathClaimKind.Shared, default, "a scaffold or shared file");
        if (SliceOf(artifact) is not { } slice) return new(PathClaimKind.Unknown, default, string.Empty);

        // A specification file is a leaf: it can be skipped without losing the slice it verifies.
        var specifications = artifact.Sources.Where(_context.Specifications.ContainsKey).ToArray();
        return specifications is [var specification] && artifact.Sources.All(source => source == specification || source == slice.Slice.Id)
            ? new(PathClaimKind.Specification, specification, $"specification '{string.Join('.', slice.Path)}.{_context.Specifications[specification].Name}'")
            : new(PathClaimKind.Slice, slice.Slice.Id, Describe(slice));
    }

    /// <summary>Finds the one slice that renders an artifact.</summary>
    /// <param name="artifact">The planned artifact.</param>
    /// <returns>The slice, or <see langword="null"/> when the sources name none or several.</returns>
    internal LocatedSemanticSlice? SliceOf(PlannedArtifact artifact)
    {
        if (artifact.Sources.IsDefaultOrEmpty) return null;

        // A slice artifact may also name contracts of other slices, so the slice it names itself decides.
        var named = artifact.Sources.Where(source => _slices.TryGetValue(source, out var located) && located.Slice.Id == source).ToArray();
        if (named.Length > 0) return named.Length == 1 ? _slices[named[0]] : null;
        if (!artifact.Sources.All(_slices.ContainsKey)) return null;
        var declaring = artifact.Sources.Select(source => _slices[source]).DistinctBy(located => located.Slice.Id).ToArray();
        return declaring.Length == 1 ? declaring[0] : null;
    }
}
