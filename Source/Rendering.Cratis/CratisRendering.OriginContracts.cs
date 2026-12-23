// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Realization;

namespace Cratis.Stage.Rendering.Cratis;

public static partial class CratisRendering
{
    /// <summary>
    /// Adds the event contracts projects of other applications, so a render at any scope uses their event types instead of generating local copies.
    /// </summary>
    /// <param name="profile">The resolved profile.</param>
    /// <param name="imports">The contracts projects to reference, one for each origin event store.</param>
    /// <returns>The profile carrying the imports, replacing any existing ones, or without any when none are given.</returns>
    /// <remarks>
    /// An application-scope render also writes the project references. For a plan from sources, use <see cref="CratisPlanOptions.OriginContracts"/>.
    /// </remarks>
    /// <exception cref="InvalidArtifactRenderContract">Thrown when a manifest or project path is invalid, or two imports share an event store.</exception>
    public static ArtifactRenderProfile WithOriginContracts(ArtifactRenderProfile profile, ImmutableArray<OriginContractsImport> imports)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var remaining = profile.Inputs.Where(input => input.Name != OriginContractsInput.Name).ToImmutableArray();
        var cleared = remaining.Length == profile.Inputs.Length
            ? profile
            : ArtifactRenderProfile.Create(profile.Target, profile.TargetVersion, profile.Renderer, profile.RendererVersion, remaining);

        return OriginContractsInput.TryWith(cleared, imports, out var updated)
            ? updated
            : throw new InvalidArtifactRenderContract(OriginContractsInput.InvalidImport);
    }
}
