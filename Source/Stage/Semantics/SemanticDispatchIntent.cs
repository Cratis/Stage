// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Semantics;

/// <summary>
/// Identifies the reaction ability invocation a dispatch intent stands for.
/// </summary>
/// <param name="Fact">The index of the causing fact.</param>
/// <param name="Trigger">The index of the reaction trigger.</param>
/// <param name="Invocation">The index of the invocation within the trigger.</param>
internal sealed record SemanticDispatchSlot(int Fact, int Trigger, int Invocation);

/// <summary>
/// A decoded ability dispatch intent record.
/// </summary>
/// <param name="SequenceNumber">The sequence number of the record in the event log.</param>
/// <param name="CauseOccurrenceId">The opaque identifier of the causing occurrence.</param>
/// <param name="Slot">The slot the intent covers.</param>
/// <param name="DispatchRef">The opaque reference to the stored dispatch input.</param>
internal sealed record SemanticDispatchIntent(ulong SequenceNumber, string CauseOccurrenceId, SemanticDispatchSlot Slot, string DispatchRef);
