// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Settles an inbox delivery against the expected event-log tail, with a separate deadline for each RPC.
/// </summary>
internal interface IAppendSemanticSettlements : IAppendSemanticFactsAtTail
{
    /// <summary>
    /// Completes publication of any recorded intent without settling the delivery again.
    /// </summary>
    /// <param name="delivery">The delivered inbox event's durable identity.</param>
    /// <param name="occurrence">The settlement occurrence metadata.</param>
    /// <returns>Whether the delivery was already settled.</returns>
    Task<bool> Replay(SemanticInboxDelivery delivery, SemanticCommandOccurrence occurrence);

    /// <summary>
    /// Appends the settlement and records the delivery together when the receipt can be stored.
    /// </summary>
    /// <param name="facts">The accepted facts.</param>
    /// <param name="occurrence">The settlement occurrence metadata.</param>
    /// <param name="expectedTail">The captured event-log tail.</param>
    /// <param name="delivery">The delivered inbox event's durable identity.</param>
    /// <returns>Whether the settlement was applied, rather than already recorded.</returns>
    Task<bool> Append(IReadOnlyList<SemanticFact> facts, SemanticCommandOccurrence occurrence, ulong expectedTail, SemanticInboxDelivery delivery);
}
