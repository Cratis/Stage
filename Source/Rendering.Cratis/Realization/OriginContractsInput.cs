// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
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
    /// Validates caller-supplied imports.
    /// </summary>
    /// <param name="imports">Caller-supplied imports.</param>
    /// <param name="references">The validated references when there are no problems, otherwise an empty array.</param>
    /// <returns>At most one problem for each import, in list order.</returns>
    internal static ImmutableArray<OriginContractsImportProblem> Check(ImmutableArray<OriginContractsImport> imports, out ImmutableArray<OriginContractsReference> references)
    {
        references = [];
        if (imports.IsDefaultOrEmpty) return [];
        if (imports.Length > MaxImports)
        {
            return [new(OriginContractsImportProblemKind.TooManyImports, null, $"At most {MaxImports} origin contracts imports are supported.")];
        }

        var stores = new HashSet<string>(StringComparer.Ordinal);
        var accepted = ImmutableArray.CreateBuilder<OriginContractsReference>(imports.Length);
        var problems = ImmutableArray.CreateBuilder<OriginContractsImportProblem>();
        for (var index = 0; index < imports.Length; index++)
        {
            var import = imports[index];
            if (!OriginContractsManifest.TryRead(import?.Manifest, out var manifest))
            {
                problems.Add(new(OriginContractsImportProblemKind.InvalidManifest, index, "The origin contracts manifest is malformed, has an unsupported version or exceeds a limit."));
                continue;
            }

            // Claim the store even when the path is refused, so a later duplicate is reported in the same check.
            var unique = stores.Add(manifest.EventStore);
            var path = import!.ProjectPath;
            if (!IsRelativePath(path))
            {
                problems.Add(new(OriginContractsImportProblemKind.InvalidProjectPath, index, $"The origin contracts project path must be a relative path of at most {MaxPathLength} characters that uses forward slashes, has any '..' segments first and has no '.' or empty segments, segments that start or end with a space or end with a dot, MSBuild expressions or special characters."));
            }
            else if (!IsFor(path, manifest.Project))
            {
                problems.Add(new(OriginContractsImportProblemKind.ProjectMismatch, index, "The origin contracts project path must end with the project file name in the manifest."));
            }
            else if (!unique)
            {
                problems.Add(new(OriginContractsImportProblemKind.DuplicateEventStore, index, "An earlier origin contracts import is for the same event store."));
            }
            else
            {
                accepted.Add(new(path, manifest));
            }
        }

        if (problems.Count == 0) references = accepted.ToImmutable();
        return problems.ToImmutable();
    }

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
        if (!Check(imports, out var references).IsEmpty) return false;

        // The per-import limits already keep these bytes within MaxInputBytes.
        var bytes = Serialize(references);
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
                    !IsRelativePath(reference.ProjectPath) || !IsFor(reference.ProjectPath, reference.Manifest.Project)) ||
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

    static bool IsRelativePath([NotNullWhen(true)] string? path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > MaxPathLength || path.Any(character =>
            char.IsControl(character) || char.IsSurrogate(character) || "\\:$%@*?;<>\"|".Contains(character)))
        {
            return false;
        }

        return path.Split('/').SkipWhile(part => part == "..").All(part =>
            part.Length > 0 && part != "." && part != ".." && part == part.Trim() && part[^1] != '.');
    }

    static bool IsFor(string path, string project) => path[(path.LastIndexOf('/') + 1)..] == project;
}
