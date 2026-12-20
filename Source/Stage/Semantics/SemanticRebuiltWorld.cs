// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Semantics;

/// <summary>
/// A world rebuilt from the event log together with the sequence number of the last record the log held.
/// </summary>
/// <param name="World">The world.</param>
/// <param name="Tail">The record tail of the log, or <see cref="ulong.MaxValue"/> for an empty log.</param>
internal sealed record SemanticRebuiltWorld(SemanticWorld World, ulong Tail)
{
    /// <summary>
    /// Describes a world whose log holds exactly one record per fact.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <returns>The rebuilt world.</returns>
    internal static SemanticRebuiltWorld FromFacts(SemanticWorld world) =>
        new(world, world.Facts.Length == 0 ? ulong.MaxValue : (ulong)world.Facts.Length - 1);
}
