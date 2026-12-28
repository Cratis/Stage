// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis;

/// <summary>Finds artifact paths a plan cannot publish, and the modeled owners to leave out so the rest can render.</summary>
/// <remarks>
/// Every modeled owner of a shared path gives way. Keeping one would publish a file at a path another construct also claims, and
/// any choice between them would follow declaration order or an identity the author cannot see. A scaffold or shared file is never left out.
/// </remarks>
static class CratisArtifactPathConflicts
{
    internal const string CollisionCode = "STAGE-CRATIS-004";
    internal const string ReservedDirectoryCode = "STAGE-CRATIS-005";

    // The warning for a skipped specification carries the same code, but its conflict is already resolved.
    internal static bool IsConflict(ArtifactRenderDiagnostic diagnostic) =>
        diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error &&
        (string.Equals(diagnostic.Code, CollisionCode, StringComparison.Ordinal) || string.Equals(diagnostic.Code, ReservedDirectoryCode, StringComparison.Ordinal));

    internal static IEnumerable<IGrouping<string, PlannedArtifact>> ByPath(IEnumerable<PlannedArtifact> artifacts) =>
        artifacts.GroupBy(artifact => artifact.RelativePath, StringComparer.OrdinalIgnoreCase);

    internal static bool IsReserved(PlannedArtifact artifact) =>
        artifact.RelativePath.StartsWith("Customizations/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Attributes every conflict to the slices and specifications that cause it.</summary>
    /// <param name="context">The application the artifacts were rendered from.</param>
    /// <param name="artifacts">Every artifact of the pass, before duplicates are removed.</param>
    /// <returns>The owners to leave out, or <see langword="null"/> when a conflict has no owner that can safely give way.</returns>
    internal static Owners? Resolve(SemanticApplicationContext context, IReadOnlyList<PlannedArtifact> artifacts)
    {
        var claims = new CratisArtifactPathClaims(context);
        var slices = new Dictionary<SemanticId, ArtifactRenderDiagnostic>();
        var specifications = new Dictionary<SemanticId, List<string>>();
        foreach (var group in artifacts.Where(IsReserved).GroupBy(claims.SliceOf))
        {
            if (group.Key is not { } slice) return null;
            slices.Add(slice.Slice.Id, Error(
                ReservedDirectoryCode,
                $"The top-level Customizations directory is reserved for user-owned files, but {CratisArtifactPathClaims.Describe(slice)} renders {Paths(group)}. Rename the modeled module or feature that would render into it.",
                slice.Slice.Id));
        }

        var collisions = ByPath(artifacts).Where(group => group.Skip(1).Any())
            .Select(group => (Path: group.Select(artifact => artifact.RelativePath).Order(StringComparer.Ordinal).First(), Claims: group.Select(claims.For).ToArray()))
            .OrderBy(collision => collision.Path, StringComparer.Ordinal);
        var sliceCollisions = new Dictionary<SemanticId, List<string>>();
        foreach (var (path, claimants) in collisions)
        {
            // Two shared files on one path leave a collision that no modeled owner can resolve.
            if (claimants.Any(claim => claim.Kind == PathClaimKind.Unknown) || claimants.Count(claim => claim.Kind == PathClaimKind.Shared) > 1) return null;
            var names = claimants.Select(claim => claim.Description).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
            var message = $"Generated artifact path '{path}' is claimed by {string.Join(" and ", names)}. Rename one of them.";
            foreach (var claim in claimants.Where(claim => claim.Kind != PathClaimKind.Shared).DistinctBy(claim => claim.Owner))
            {
                var owners = claim.Kind == PathClaimKind.Specification ? specifications : sliceCollisions;
                if (!owners.TryGetValue(claim.Owner, out var messages)) owners.Add(claim.Owner, messages = []);
                messages.Add(message);
            }
        }

        foreach (var (slice, messages) in sliceCollisions)
        {
            // A slice below the reserved directory is already left out for that reason.
            slices.TryAdd(slice, Error(CollisionCode, string.Join(' ', messages), slice));
        }

        return new(
            Ordered(slices.Values),
            Ordered(specifications.Select(entry => new ArtifactRenderDiagnostic(
                CollisionCode,
                ArtifactRenderDiagnosticSeverity.Warning,
                $"Skipped specification '{context.Specifications[entry.Key].Name}' ({CollisionCode}): {string.Join(' ', entry.Value)}",
                entry.Key))));
    }

    static string Paths(IEnumerable<PlannedArtifact> artifacts) =>
        string.Join(", ", artifacts.Select(artifact => $"'{artifact.RelativePath}'").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

    static ImmutableArray<ArtifactRenderDiagnostic> Ordered(IEnumerable<ArtifactRenderDiagnostic> diagnostics) =>
        [.. diagnostics.OrderBy(diagnostic => diagnostic.Artifact.ToString(), StringComparer.Ordinal)];

    static ArtifactRenderDiagnostic Error(string code, string message, SemanticId artifact) =>
        new(code, ArtifactRenderDiagnosticSeverity.Error, message, artifact);

    /// <summary>The owners that give way.</summary>
    /// <param name="Slices">One error per slice to omit with everything proven to depend on it.</param>
    /// <param name="Specifications">One warning per specification to skip on its own.</param>
    internal sealed record Owners(ImmutableArray<ArtifactRenderDiagnostic> Slices, ImmutableArray<ArtifactRenderDiagnostic> Specifications);
}
