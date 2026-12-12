// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders the declared source and stream identity types for code-to-model recovery.
/// </summary>
internal static class SemanticEventSourceIdentityTypesRenderer
{
    internal const string EventSourceIdentifierTypeKey = "Cratis.Screenplay.EventSourceIdentifierType";
    internal const string StreamIdTypeKey = "Cratis.Screenplay.StreamIdType";
    internal const string StreamIdPartTypesKey = "Cratis.Screenplay.StreamIdPartTypes";

    internal static RenderedFile? Render(SemanticEventSource source, SemanticApplicationContext context)
    {
        var types = new SemanticTypeSystem(context);
        var attributes = new List<string>();
        var sources = new List<SemanticId> { source.Id };
        if (source.IdentifierType is { } identifier)
        {
            attributes.Add(Attribute(EventSourceIdentifierTypeKey, [source.SourceKind, types.Type(identifier)]));
        }

        foreach (var stream in source.Streams.OrderBy(stream => stream.StreamKind, StringComparer.Ordinal))
        {
            if (stream.StreamIdType is { } type)
            {
                attributes.Add(Attribute(StreamIdTypeKey, [source.SourceKind, stream.StreamKind, types.Type(type)]));
            }
            else if (!stream.StreamIdParts.IsDefaultOrEmpty)
            {
                attributes.Add(Attribute(StreamIdPartTypesKey, [source.SourceKind, stream.StreamKind, .. stream.StreamIdParts.Select(part => types.Type(part.Type))]));
            }
            else
            {
                continue;
            }
            sources.Add(stream.Id);
        }

        if (attributes.Count == 0) return null;

        return new(string.Join('/', context.Domain.Append("EventSources").Append($"{SemanticEventSourceArtifactRenderer.ClassName(source)}.IdentityTypes.cs")), $$"""
            // Copyright (c) Cratis. All rights reserved.
            // Licensed under the MIT license. See LICENSE file in the project root for full license information.

            // Declared event source identifier and stream-id types, as rendered C# types, for Arc's Screenplay generator.
            {{string.Join('\n', attributes)}}
            """)
        {
            Sources = [.. sources]
        };
    }

    static string Attribute(string key, IEnumerable<string> fields) =>
        $"[assembly: global::System.Reflection.AssemblyMetadataAttribute(\"{key}\", {CSharpCodeBuilder.StringLiteral(SemanticStreamIdFormatter.EncodeComposite(fields))})]";
}
