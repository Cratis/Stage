// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;
using Cratis.Stage.Contracts.Rendering;

namespace Cratis.Stage.Rendering.Cratis.for_CratisBackendApplicationScaffold.given;

// Restores only the absence of Program.cs's terminal 404 for /.cratis/on-behalf (Cratis/Stage#995) for historical freezes.
internal static class OnBehalfReservation
{
    const string Reservation = "app.Map(\"/.cratis/on-behalf/{**rest}\", (string? rest) => Results.NotFound());\n";

    internal static ImmutableArray<ArtifactRenderInput> Restore(ImmutableArray<ArtifactRenderInput> inputs) =>
        [.. inputs.Select(input => input.Name == "cratis-scaffold:text:Program.cs"
            ? CratisArtifactRenderInput.CreateText("Program.cs", input.Version, RestoreProgram(Encoding.UTF8.GetString(input.Bytes.AsSpan())))
            : input)];

    internal static PlannedArtifact Restore(PlannedArtifact artifact) => artifact.RelativePath == "Program.cs"
        ? PlannedArtifact.CreateText(artifact.RelativePath, RestoreProgram(Encoding.UTF8.GetString(artifact.Bytes.AsSpan())), artifact.Sources)
        : artifact;

    static string RestoreProgram(string text)
    {
        if (text.Split(Reservation, StringSplitOptions.None).Length != 2)
        {
            throw new InvalidOperationException("The frozen Program.cs no longer contains the exact on-behalf reservation.");
        }

        return text.Replace(Reservation, string.Empty, StringComparison.Ordinal);
    }
}
