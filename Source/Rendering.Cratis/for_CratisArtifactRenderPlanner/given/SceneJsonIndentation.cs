// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Scene;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;

// Undo only the whitespace added in Cratis/Stage#1279; reserializing could also hide changes to token spelling.
internal static class SceneJsonIndentation
{
    public static PlannedArtifact Restore(PlannedArtifact artifact) =>
        string.Equals(artifact.RelativePath, SceneCompositionInput.RelativePath, StringComparison.Ordinal) ||
        string.Equals(artifact.RelativePath, StageSceneDocument.RelativePath, StringComparison.Ordinal)
        ? PlannedArtifact.CreateText(artifact.RelativePath, Compact(Encoding.UTF8.GetString(artifact.Bytes.AsSpan())), artifact.Sources)
        : artifact;

    public static string Compact(string json)
    {
        var result = new StringBuilder(json.Length);
        var inString = false;
        for (var i = 0; i < json.Length; i++)
        {
            var character = json[i];
            if (!inString && character is ' ' or '\t' or '\r' or '\n') continue;

            result.Append(character);
            if (inString && character == '\\') result.Append(json[++i]);
            else if (character == '"') inString = !inString;
        }

        return result.ToString();
    }
}
