// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Realization;

/// <summary>
/// Binds caller-supplied manifests and project paths into the hashed render profile.
/// </summary>
internal static class OriginContractsInput
{
    /// <summary>The optional render profile input name.</summary>
    internal const string Name = "cratis-realization:origin-contracts";

    /// <summary>The source planning diagnostic for refused import options.</summary>
    internal const string InvalidImportCode = "STAGE-PLAN-035";

    /// <summary>The explanation for refused import options.</summary>
    internal const string InvalidImport = "Origin contracts require valid, supported manifests with unique event stores and relative project paths matching the manifest project names.";

    const string Version = "1";
    const int MaxImports = 16;
    const int MaxPathLength = 1024;
    const int MaxInputBytes = MaxImports * (OriginContractsManifest.MaxBytes + (MaxPathLength * 6) + 64);

    /// <summary>
    /// Adds a canonical input for the option, leaving a profile with no option unchanged.
    /// </summary>
    /// <param name="profile">The base profile.</param>
    /// <param name="imports">Caller-supplied imports.</param>
    /// <param name="updated">The profile including any imported contracts.</param>
    /// <returns>Whether all supplied imports are admissible as profile input.</returns>
    internal static bool TryWith(ArtifactRenderProfile profile, ImmutableArray<OriginContractsImport> imports, out ArtifactRenderProfile updated)
    {
        updated = profile;
        if (imports.IsDefaultOrEmpty) return true;
        if (imports.Length > MaxImports) return false;

        var references = ImmutableArray.CreateBuilder<OriginContractsReference>(imports.Length);
        foreach (var import in imports)
        {
            if (import is null || !OriginContractsManifest.TryRead(import.Manifest, out var manifest) || !ValidPath(import.ProjectPath, manifest.Project)) return false;
            references.Add(new(import.ProjectPath, manifest));
        }
        if (!Unique(references)) return false;

        var bytes = Serialize(references);
        if (bytes.Length > MaxInputBytes) return false;
        var input = ArtifactRenderInput.Create(Name, Version, [.. bytes]);
        updated = ArtifactRenderProfile.Create(profile.Target, profile.TargetVersion, profile.Renderer, profile.RendererVersion, [.. profile.Inputs, input]);
        return true;
    }

    /// <summary>
    /// Admits only the canonical, validated representation of the profile input.
    /// </summary>
    /// <param name="profile">The profile to check.</param>
    /// <param name="references">The validated references, or an empty array if the profile carries none.</param>
    /// <returns>Whether the profile contains no imports or a valid set of imports.</returns>
    internal static bool TryRead(ArtifactRenderProfile profile, out ImmutableArray<OriginContractsReference> references)
    {
        references = [];
        var inputs = profile.Inputs.Where(input => input.Name == Name).ToArray();
        if (inputs.Length == 0) return true;
        if (inputs.Length != 1 || inputs[0].Version != Version || inputs[0].Bytes.Length > MaxInputBytes) return false;

        var bytes = inputs[0].Bytes.AsSpan();
        try
        {
            var candidate = JsonSerializer.Deserialize<ImmutableArray<OriginContractsReference>>(bytes, OriginContractsManifest.StrictJson);
            if (candidate.IsDefaultOrEmpty || candidate.Length > MaxImports ||
                candidate.Any(reference => reference?.Manifest?.IsValid() != true ||
                    !ValidPath(reference.ProjectPath, reference.Manifest.Project)) ||
                !Unique(candidate) || !bytes.SequenceEqual(Serialize(candidate)))
            {
                return false;
            }

            references = candidate;
            return true;
        }
        catch (Exception exception) when (exception is JsonException or EncoderFallbackException or InvalidGeneratedIdentifier)
        {
            return false;
        }
    }

    static byte[] Serialize(IEnumerable<OriginContractsReference> references) => JsonSerializer.SerializeToUtf8Bytes(
        references.OrderBy(reference => reference.Manifest.EventStore, StringComparer.Ordinal)
            .Select(reference => reference with { Manifest = reference.Manifest.Canonical() }).ToArray(),
        OriginContractsManifest.StrictJson);

    static bool Unique(IEnumerable<OriginContractsReference> references)
    {
        var stores = new HashSet<string>(StringComparer.Ordinal);
        return references.All(reference => stores.Add(reference.Manifest.EventStore));
    }

    static bool ValidPath(string? path, string project)
    {
        if (string.IsNullOrEmpty(path) || path.Length > MaxPathLength || path.Any(character =>
            char.IsControl(character) || char.IsSurrogate(character) || "\\:$%@*?;<>\"|".Contains(character)))
        {
            return false;
        }

        var parts = path.Split('/');
        return parts[^1] == project && parts.SkipWhile(part => part == "..").All(part =>
            part.Length > 0 && part != "." && part != ".." && part == part.Trim() && part[^1] != '.');
    }
}
