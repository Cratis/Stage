// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisBackendApplicationScaffold.given;
using Cratis.Stage.Rendering.Cratis.for_CratisFrontendApplicationScaffold.given;
using Cratis.Stage.Rendering.Cratis.Scaffolding;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_the_application_user_interface.given;

/// <summary>
/// Computes a version-independent fingerprint of a plan: every artifact's path, content hash and sources, and every
/// diagnostic. The plan digest also covers the renderer version, which changes with every build; this does not.
/// Only the two exact current Screenplay scaffold pins (6.33.0 baseline) and the two Choreography pins (2.12.0 baseline) are normalized.
/// </summary>
public static class PlanFingerprint
{
    /// <summary>
    /// Computes the fingerprint.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="restoreSceneIndentation">Whether to restore the compact scene JSON used by previous pins.</param>
    /// <param name="restoreLocalSettingsAndCustomizations">Whether to restore the pre-customizations README and main.tsx.</param>
    /// <param name="restoreOnBehalfReservation">Whether to restore Program.cs without its terminal 404 for /.cratis/on-behalf.</param>
    /// <returns>The lowercase hexadecimal SHA-256 of the canonical listing.</returns>
    public static string Of(ArtifactRenderPlan plan, bool restoreSceneIndentation = false, bool restoreLocalSettingsAndCustomizations = false, bool restoreOnBehalfReservation = false)
    {
        var listing = new StringBuilder();
        var artifacts = restoreOnBehalfReservation ? plan.Artifacts.Select(OnBehalfReservation.Restore) : plan.Artifacts;
        if (restoreSceneIndentation) artifacts = artifacts.Select(SceneJsonIndentation.Restore);
        if (restoreLocalSettingsAndCustomizations) artifacts = artifacts.Select(LocalSettingsReadme.Restore).Select(CustomizationsHook.Restore);
        foreach (var artifact in artifacts.OrderBy(artifact => artifact.RelativePath, StringComparer.Ordinal))
        {
            listing.Append(artifact.RelativePath).Append('\0').Append(ArtifactHash(artifact)).Append('\0')
                .AppendJoin(',', artifact.Sources.Select(source => source.ToString()).Order(StringComparer.Ordinal)).Append('\n');
        }

        foreach (var diagnostic in plan.Diagnostics.Select(diagnostic => $"{diagnostic.Code}\0{diagnostic.Severity}\0{diagnostic.Artifact}\0{diagnostic.Message}").Order(StringComparer.Ordinal))
        {
            listing.Append(diagnostic).Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(listing.ToString())));
    }

    static string ArtifactHash(PlannedArtifact artifact)
    {
        if (!artifact.RelativePath.EndsWith("Directory.Packages.props", StringComparison.Ordinal)) return artifact.Sha256;
        var text = WithoutBclCryptographyPin(Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))
            .Replace($"Include=\"Cratis.Screenplay\" Version=\"{ScaffoldPackageVersions.Screenplay}\"", "Include=\"Cratis.Screenplay\" Version=\"6.33.0\"", StringComparison.Ordinal)
            .Replace($"Include=\"Cratis.Screenplay.Matching\" Version=\"{ScaffoldPackageVersions.ScreenplayMatching}\"", "Include=\"Cratis.Screenplay.Matching\" Version=\"6.33.0\"", StringComparison.Ordinal)
            .Replace($"Include=\"Cratis.Choreography\" Version=\"{ScaffoldPackageVersions.Choreography}\"", "Include=\"Cratis.Choreography\" Version=\"2.12.0\"", StringComparison.Ordinal)
            .Replace($"Include=\"Cratis.Choreography.Chronicle\" Version=\"{ScaffoldPackageVersions.ChoreographyChronicle}\"", "Include=\"Cratis.Choreography.Chronicle\" Version=\"2.12.0\"", StringComparison.Ordinal);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    // The Microsoft.Bcl.Cryptography security pin (GHSA-jhxf-6qff-p2jg) postdates the frozen bytes: drop it, with its comment.
    static string WithoutBclCryptographyPin(string text) =>
        string.Join('\n', text.Split('\n').Where(line => !line.Contains("GHSA-jhxf-6qff-p2jg", StringComparison.Ordinal) && !line.Contains("Include=\"Microsoft.Bcl.Cryptography\"", StringComparison.Ordinal)));
}
