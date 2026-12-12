// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Realization;

/// <summary>
/// Carries the rehearsals of an application and the rehearsal values of its system settings in the hashed render profile.
/// </summary>
/// <remarks>
/// Only a canonical encoding is admitted, so the digest of the profile identifies the rehearsals. A profile without this input declares none,
/// which keeps the bytes and digest every existing profile has.
/// </remarks>
internal static class RehearsalsInput
{
    /// <summary>
    /// The name of the profile input.
    /// </summary>
    internal const string Name = "cratis-realization:rehearsals";

    const string Version = "1";

    static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Adds the rehearsals to a profile, replacing any it carries.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <param name="rehearsals">The <see cref="RealizedRehearsals"/>.</param>
    /// <returns>The profile carrying the rehearsals, or unchanged when there are none.</returns>
    internal static ArtifactRenderProfile With(ArtifactRenderProfile profile, RealizedRehearsals rehearsals)
    {
        // Absence is the legacy profile: do not add an empty input or perturb its digest.
        if (rehearsals.IsEmpty)
        {
            return profile;
        }

        var canonical = RealizedRehearsals.Create(rehearsals.Declarations, rehearsals.Settings);
        return ArtifactRenderProfile.Create(profile.Target, profile.TargetVersion, profile.Renderer, profile.RendererVersion, [.. profile.Inputs.Where(candidate => candidate.Name != Name), Create(canonical)]);
    }

    /// <summary>
    /// Reads the rehearsals a profile carries, checking them against the model when there is one.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <param name="model">The model the profile renders, or <see langword="null"/> to read the profile on its own.</param>
    /// <param name="rehearsals">The rehearsals; <see cref="RealizedRehearsals.None"/> when the profile carries none.</param>
    /// <returns><see langword="false"/> when the input is duplicated, malformed, not canonical or names what the model does not declare.</returns>
    internal static bool TryRead(ArtifactRenderProfile profile, ExecutableSemanticModel? model, out RealizedRehearsals rehearsals)
    {
        rehearsals = RealizedRehearsals.None;
        var inputs = profile.Inputs.Where(input => input.Name == Name).ToArray();
        if (inputs.Length == 0) return true;
        if (inputs.Length != 1 || inputs[0].Version != Version) return false;
        try
        {
            var wire = JsonSerializer.Deserialize<Wire>(inputs[0].Bytes.AsSpan(), _options);
            if (wire?.Rehearsals is null || wire.Settings is null) return false;
            var declared = wire.Rehearsals.OfType<WireRehearsal>().ToArray();
            var values = wire.Settings.OfType<WireSetting>().ToArray();
            if (declared.Length != wire.Rehearsals.Length || values.Length != wire.Settings.Length || declared.Any(rehearsal => rehearsal.Grants is null || rehearsal.Suspends is null)) return false;
            var read = RealizedRehearsals.Create(
                declared.Select(rehearsal => new RealizedRehearsal(rehearsal.Name ?? string.Empty, rehearsal.Description, [.. rehearsal.Grants!], [.. rehearsal.Suspends!])),
                values.Select(setting => new RealizedRehearsalSetting(setting.Rehearsal ?? string.Empty, setting.System ?? string.Empty, setting.Setting ?? string.Empty, setting.Value, setting.Secret)));
            if (read.IsEmpty || !Admissible(read, model)) return false;

            var canonical = Create(read);
            if (canonical.Sha256 != inputs[0].Sha256 || !canonical.Bytes.SequenceEqual(inputs[0].Bytes)) return false;
            rehearsals = read;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    static bool Admissible(RealizedRehearsals rehearsals, ExecutableSemanticModel? model)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (rehearsals.Declarations.Any(rehearsal => !RealizedRehearsals.IsValidName(rehearsal.Name) || !names.Add(rehearsal.Name))) return false;
        if (rehearsals.Declarations.Any(rehearsal => rehearsal.Grants.Any(string.IsNullOrWhiteSpace) || !rehearsal.Suspends.All(IsPartPath))) return false;

        var settings = new HashSet<(string, string, string)>();
        foreach (var setting in rehearsals.Settings)
        {
            var declared = rehearsals.Find(setting.Rehearsal);
            if (declared is null || !string.Equals(declared.Name, setting.Rehearsal, StringComparison.Ordinal)) return false;
            if (string.IsNullOrWhiteSpace(setting.System) || string.IsNullOrWhiteSpace(setting.Setting)) return false;
            if ((setting.Value is null) == (setting.Secret is null) || (setting.Secret is not null && string.IsNullOrWhiteSpace(setting.Secret))) return false;
            if (!settings.Add((setting.Rehearsal, setting.System, setting.Setting))) return false;
        }

        if (model is null) return true;
        var audiences = (model.Application.Audiences.IsDefault ? [] : model.Application.Audiences).Select(audience => audience.Name).ToHashSet(StringComparer.Ordinal);
        var parts = Parts(model.Application);
        return rehearsals.Declarations.All(rehearsal => rehearsal.Grants.All(audiences.Contains) && rehearsal.Suspends.All(parts.Contains));
    }

    // A part path names a module, a feature below it, a nested feature or a slice, separated by '/'.
    static bool IsPartPath(string path) =>
        !string.IsNullOrWhiteSpace(path) && path.Split('/').All(segment => segment.Length > 0 && !segment.Any(char.IsWhiteSpace));

    static HashSet<string> Parts(SemanticApplication application)
    {
        var parts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var module in application.Modules)
        {
            parts.Add(module.Name);
            foreach (var feature in module.Features)
            {
                AddFeature(parts, module.Name, feature);
            }
        }

        return parts;
    }

    static void AddFeature(HashSet<string> parts, string parent, SemanticFeature feature)
    {
        var path = $"{parent}/{feature.Name}";
        parts.Add(path);
        foreach (var slice in feature.Slices)
        {
            parts.Add($"{path}/{slice.Name}");
        }

        foreach (var nested in feature.Features)
        {
            AddFeature(parts, path, nested);
        }
    }

    static ArtifactRenderInput Create(RealizedRehearsals rehearsals) => ArtifactRenderInput.Create(Name, Version, [.. Serialize(rehearsals)]);

    static byte[] Serialize(RealizedRehearsals rehearsals) =>
        JsonSerializer.SerializeToUtf8Bytes(
            new Wire(
                [.. rehearsals.Declarations.Select(rehearsal => new WireRehearsal(rehearsal.Name, rehearsal.Description, [.. rehearsal.Grants], [.. rehearsal.Suspends]))],
                [.. rehearsals.Settings.Select(setting => new WireSetting(setting.Rehearsal, setting.System, setting.Setting, setting.Value, setting.Secret))]),
            _options);

    sealed record WireRehearsal(string? Name, string? Description, string[]? Grants, string[]? Suspends);

    sealed record WireSetting(string? Rehearsal, string? System, string? Setting, string? Value, string? Secret);

    sealed record Wire(WireRehearsal?[]? Rehearsals, WireSetting?[]? Settings);
}
