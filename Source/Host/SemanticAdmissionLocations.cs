// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Host;

internal static class SemanticAdmissionLocations
{
    internal static IReadOnlyList<object> Describe(SemanticRuntimeAdmission? admission, SemanticBodyExecution? bodies, LoadedSemanticModel? loaded)
    {
        var entries = admission?.Entries ?? [];
        if (bodies is null || loaded?.SourceOrigin is not { } origin) return entries;
        var paths = origin.Documents.Values.ToHashSet(StringComparer.Ordinal);
        var locations = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var body in bodies.Manifest.Entries)
        {
            if (BodyDiagnostics.ReadLocation(body, paths) is { } source)
                locations[body.DiagnosticMessage!] = new { source.Path, source.Line };
        }
        return [.. entries.Select(entry => entry.Details is not null && locations.TryGetValue(entry.Details, out var location)
            ? new { entry.Artifact, entry.Kind, entry.Status, entry.Capability, entry.Details, location } : (object)entry)];
    }
}
