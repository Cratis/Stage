// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Reads the facts of selected events from the event log as it returns them now.
/// </summary>
internal interface ISemanticPersonalFactReader
{
    /// <summary>
    /// Reads every fact of the given events, from the start of the event log.
    /// </summary>
    /// <param name="events">The contracts of the events to read.</param>
    /// <param name="through">The last sequence number to include.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The facts, in event-log order.</returns>
    Task<ImmutableArray<SemanticFact>> Read(IReadOnlyCollection<SemanticId> events, ulong through, CancellationToken cancellationToken = default);
}
