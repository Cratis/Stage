// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Scene;

/// <summary>
/// Finds authored command names that cannot be bound unambiguously in the shared user interface.
/// </summary>
internal static class AmbiguousSceneCommandNames
{
    /// <summary>
    /// The diagnostic code for an authored command name shared by distinct commands in the user interface.
    /// </summary>
    public const string DiagnosticCode = "STAGE-SCREEN-008";

    /// <summary>
    /// Finds ambiguous command names among the slices whose user interface is present.
    /// </summary>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="slices">The slices whose user interface is present, in model order.</param>
    /// <returns>One error per ambiguous authored command name, in ordinal name order.</returns>
    public static IEnumerable<ArtifactRenderDiagnostic> In(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices)
    {
        var ambiguous = slices.SelectMany(slice => slice.Slice.Commands.Select(command => (Slice: slice, Command: command)))
            .GroupBy(entry => entry.Command.Name, StringComparer.Ordinal)
            .Where(group => group.Select(entry => entry.Command.Id).Distinct().Count() > 1)
            .OrderBy(group => group.Key, StringComparer.Ordinal);

        foreach (var group in ambiguous)
        {
            var declaringSlices = group.Select(entry => entry.Slice)
                .DistinctBy(slice => slice.Slice.Id)
                .Select(slice => string.Join('.', [slice.Module.Name, .. slice.FeaturePath.Select(feature => feature.Name), slice.Slice.Name]));
            var message = $"The command name '{group.Key}' is declared by more than one slice whose user interface is present ({string.Join(", ", declaringSlices)}); Scene and the Stage module bind commands by name, so rename all but one.";
            yield return new ArtifactRenderDiagnostic(DiagnosticCode, ArtifactRenderDiagnosticSeverity.Error, message, context.Application.Id);
        }
    }
}
