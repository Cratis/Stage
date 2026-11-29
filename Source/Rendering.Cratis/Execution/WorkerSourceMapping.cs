// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Execution;

internal sealed record WorkerSourceMapping(string Cache, string Root, IReadOnlyDictionary<DocumentId, string> Documents)
{
    internal static WorkerSourceMapping? TryCreate(LoadedSemanticModel loaded, string? cache, ref ArtifactRenderProfile profile)
    {
        if (cache is null || loaded.SourceOrigin is not { Documents.Count: > 0 } origin) return null;
        try
        {
            var relative = Path.GetRelativePath(cache, origin.Root).Replace(Path.DirectorySeparatorChar, '/');
            var mapped = CratisRendering.WithSourceLineMapping(profile, relative == "." ? string.Empty : relative, origin.Documents);

            // Validate every spelling before attempting any filesystem access.
            if (origin.Documents.Values.Any(path => path.Any(char.IsWhiteSpace))) return null;
            if (!WorkerDocumentProbe.CanReadAll(origin.Root, origin.Documents.Values)) return null;
            profile = mapped;
            return new(cache, origin.Root, origin.Documents);
        }
        catch (Exception error) when (error is InvalidArtifactRenderContract or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    internal (string Path, int Line)? Resolve(Microsoft.CodeAnalysis.Diagnostic diagnostic)
    {
        var span = diagnostic.Location.GetMappedLineSpan();
        var tree = diagnostic.Location.SourceTree;
        if (!span.HasMappedPath || tree is null || Path.GetDirectoryName(tree.FilePath) != Cache) return null;
        var resolved = Path.GetFullPath(span.Path, Cache);
        var display = Path.GetRelativePath(Root, resolved).Replace(Path.DirectorySeparatorChar, '/');
        return Documents.Values.Contains(display, StringComparer.Ordinal) ? (display, span.StartLinePosition.Line + 1) : null;
    }
}
