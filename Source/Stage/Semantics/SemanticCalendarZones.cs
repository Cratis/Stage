// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Semantics;

/// <summary>Supplies host-owned calendar zones to semantic commands and queries.</summary>
/// <param name="ContextTimeZone">The zone for the built-in timeZone context member.</param>
/// <param name="ContextTimeZones">The zones for named application context members.</param>
public sealed record SemanticCalendarZones(string? ContextTimeZone, ImmutableDictionary<string, string> ContextTimeZones)
{
    /// <summary>Gets a calendar configuration with no supplied zones.</summary>
    public static SemanticCalendarZones Empty { get; } = new(null, []);

    internal SemanticExecutionRequest Apply(SemanticExecutionRequest request) => request with
    {
        ContextTimeZone = request.ContextTimeZone ?? ContextTimeZone,
        ContextTimeZones = request.ContextTimeZones.IsEmpty ? ContextTimeZones : request.ContextTimeZones
    };
}
