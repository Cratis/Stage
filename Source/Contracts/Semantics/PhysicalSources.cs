// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Semantics;

internal sealed record PhysicalSources(string Root, string[] Files)
{
    internal (string Root, ImmutableDictionary<DocumentId, string> Documents)? OriginFor(SemanticDocumentSet compiled)
    {
        var documents = compiled.Documents.ToImmutableDictionary(document => document.Id, document => document.DisplayPath);
        var opened = Files.Select(path => Path.GetRelativePath(Root, path).Replace(Path.DirectorySeparatorChar, '/'));
        if (!opened.Order(StringComparer.Ordinal).SequenceEqual(documents.Values.Order(StringComparer.Ordinal), StringComparer.Ordinal)) return null;
        return (Path.GetFullPath(Root), documents);
    }
}
