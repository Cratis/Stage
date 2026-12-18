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
    /// Gets the resolution of a reference that is kept as authored.
    /// </summary>
    public static CommandSceneResolution Unchanged { get; } = new(null, []);

    /// <summary>
    /// Gets a value indicating whether the reference names a shared command without identifying exactly one of them.
    /// </summary>
    public bool IsAmbiguous => Candidates.Count > 0;
}
