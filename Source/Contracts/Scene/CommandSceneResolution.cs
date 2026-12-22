// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// The outcome of resolving a Scene command reference to a command key.
/// </summary>
/// <param name="Key">The key the reference resolves to; <see langword="null"/> when the reference is kept as authored or cannot be resolved.</param>
/// <param name="Candidates">The keys of the commands sharing the name an unresolvable reference names; empty otherwise.</param>
internal sealed record CommandSceneResolution(string? Key, IReadOnlyList<string> Candidates)
{
    /// <summary>
    /// The code of the refusal of an authored reference that does not identify exactly one command.
    /// </summary>
    public const string AmbiguousReferenceCode = "STAGE-SCREEN-008";

    /// <summary>
    /// Gets the resolution of a reference that is kept as authored.
    /// </summary>
    public static CommandSceneResolution Unchanged { get; } = new(null, []);

    /// <summary>
    /// Gets a value indicating whether the reference names a shared command without identifying exactly one of them.
    /// </summary>
    public bool IsAmbiguous => Candidates.Count > 0;

    /// <summary>
    /// Describes the ambiguous reference and the commands it could name.
    /// </summary>
    /// <param name="reference">The authored reference.</param>
    /// <param name="scope">The scope that authored it, outermost first.</param>
    /// <returns>The refusal message.</returns>
    public string DescribeAmbiguity(string reference, string[] scope)
    {
        var place = scope.Length == 0 ? "the application" : $"'{string.Join('.', scope)}'";
        return $"The authored Scene reference to command '{reference}' in {place} does not identify exactly one of the commands sharing that name ({string.Join(", ", Candidates.Select(candidate => $"'{candidate}'"))}); reference it from a screen of the slice that declares it, or qualify it with that slice's path.";
    }
}
