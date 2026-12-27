// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Semantics;

/// <summary>
/// Refuses an observable query that narrows its rows by a policy: the generated application narrows a list once, not each update it sends.
/// </summary>
[SuppressMessage("Design", "MA0182", Justification = "Used by the Stage engine and the Cratis renderer through InternalsVisibleTo.")]
internal static class SemanticLiveNarrowing
{
    internal static string? Refusal(SemanticKeyedQuery query) =>
        query.Delivery == SemanticQueryDelivery.Live && query.Narrowing is { } narrowing
            ? $"Observable query '{query.Name}' cannot narrow its rows by policy '{narrowing.Name}'. Remove 'observable' to narrow the rows of a snapshot query."
            : null;
}
