// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Defines a runtime that can decide a graph query's authorization from the state it has recorded.
/// </summary>
internal interface ISemanticGraphAccess
{
    /// <summary>
    /// Decides whether a caller may run a graph query, from the state recorded up to now.
    /// </summary>
    /// <param name="query">The graph query.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="arguments">The argument values the query is run with.</param>
    /// <param name="rows">What to read when the caller is allowed, or null when only the decision is needed.</param>
    /// <returns>The decision, with the rows of the same state when they were asked for.</returns>
    Task<SemanticGraphAccess> Decide(
        SemanticGraphQuery query,
        SemanticCaller caller,
        IReadOnlyDictionary<string, SemanticValue> arguments,
        SemanticGraphFoldRequest? rows = null);
}
