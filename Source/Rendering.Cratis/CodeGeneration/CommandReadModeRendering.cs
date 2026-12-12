// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.CodeGeneration;

/// <summary>Renders an explicit application command read mode as assembly metadata.</summary>
internal static class CommandReadModeRendering
{
    internal const string Path = "GeneratedCommands/CommandReadMode.cs";
    internal const string MetadataKey = "Cratis.Screenplay.CommandReadMode";

    internal static RenderedFile? Render(SemanticApplication application)
    {
        if (application.CommandReadMode is not { } mode) return null;

        var token = mode switch
        {
            SemanticCommandReadMode.Protected => "protected",
            _ => throw new ArgumentOutOfRangeException(nameof(application), mode, "Unknown command read mode.")
        };

        return new(Path, $$"""
            // Copyright (c) Cratis. All rights reserved.
            // Licensed under the MIT license. See LICENSE file in the project root for full license information.

            // The application declares 'command reads protected'. Arc's Screenplay generator recovers the read mode from this metadata.
            [assembly: global::System.Reflection.AssemblyMetadataAttribute("{{MetadataKey}}", "{{token}}")]
            """);
    }
}
