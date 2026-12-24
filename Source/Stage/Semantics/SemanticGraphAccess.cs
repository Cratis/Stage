// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Represents the decision on whether a caller may run a graph query. Only <see cref="Allowed"/> lets the caller in, and nothing else can be mistaken for it.
/// </summary>
internal abstract record SemanticGraphAccess
{
    SemanticGraphAccess()
    {
    }

    /// <summary>
    /// The caller may run the query.
    /// </summary>
    /// <param name="Rows">The rows of the state that allowed the caller, or null when they were not asked for or could not be read.</param>
    internal sealed record Allowed(IReadOnlyList<Dictionary<string, SemanticValue>>? Rows = null) : SemanticGraphAccess;

    /// <summary>
    /// The caller may not run the query.
    /// </summary>
    internal sealed record Denied : SemanticGraphAccess;

    /// <summary>
    /// The authorization cannot be decided, so the query is refused as unsupported.
    /// </summary>
    /// <param name="Details">Why, without anything read from the state or the store.</param>
    internal sealed record Undecided(string Details) : SemanticGraphAccess;
}
