// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Naming.Imports;

namespace Cratis.Stage.Rendering.Cratis.Scaffolding;

/// <summary>Adds the same in-process Orleans test harness used by Choreography to applications that emit lifecycle specifications.</summary>
internal static class LifecycleSpecificationScaffold
{
    const string VersionMarker = "    <PackageVersion Include=\"NSubstitute\"";
    const string ReferenceMarker = "    <PackageReference Include=\"NSubstitute\"";
    const string PackageVersion = $"    <PackageVersion Include=\"{LifecycleSpecificationCatalog.Package}\" Version=\"{LifecycleSpecificationCatalog.Version}\" />\n";

    internal static PlannedArtifact Patch(PlannedArtifact artifact)
    {
        var (marker, reference) = artifact.RelativePath switch
        {
            "Directory.Packages.props" => (VersionMarker, PackageVersion),
            var path when path.EndsWith(".csproj", StringComparison.Ordinal) => (ReferenceMarker, $"    <PackageReference Include=\"{LifecycleSpecificationCatalog.Package}\" />\n"),
            _ => (null, null)
        };
        if (marker is null) return artifact;

        var content = Encoding.UTF8.GetString(artifact.Bytes.AsSpan());
        var insertion = content.IndexOf(marker, StringComparison.Ordinal);
        return insertion < 0 ? artifact : PlannedArtifact.CreateText(artifact.RelativePath, content.Insert(insertion, reference!), artifact.Sources);
    }

    // Pins the test kit beside NSubstitute, where the single-service scaffold pins it, in central package content.
    internal static string PinVersion(string directoryPackages)
    {
        var insertion = directoryPackages.IndexOf(VersionMarker, StringComparison.Ordinal);
        return insertion < 0 ? directoryPackages : directoryPackages.Insert(insertion, PackageVersion);
    }
}
