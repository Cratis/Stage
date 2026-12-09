// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// The exception thrown when a screen's fixed data filter cannot be sent as a query argument, so the screen is refused instead of fetching unfiltered rows.
/// </summary>
/// <param name="screen">The screen that fixes the filter.</param>
/// <param name="query">The name of the query the screen reads.</param>
/// <param name="filter">The name or identity of the filter.</param>
/// <param name="reason">Why the filter cannot be applied.</param>
public sealed class InvalidScreenDataFilter(SemanticScreen screen, string query, string filter, string reason)
    : Exception($"Screen '{screen.Name}' query '{query}' cannot apply fixed filter '{filter}': {reason}.")
{
    /// <summary>
    /// The diagnostic code of a refused screen data filter.
    /// </summary>
    public const string Code = "STAGE-ESM-016";

    /// <summary>
    /// Gets the identity of the screen that fixes the filter.
    /// </summary>
    public SemanticId Screen { get; } = screen.Id;
}
