// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Stage.Contracts.Semantics;

namespace Cratis.Stage.Semantics;

/// <summary>
/// The result of reading the dispatch intents recorded in an event log.
/// </summary>
/// <param name="Committed">The readable intents, one per slot, ordered by sequence number.</param>
/// <param name="Diagnostics">The warnings for records that are unreadable or conflict; such records are never acted on.</param>
internal sealed record SemanticDispatchIntentInventory(ImmutableArray<SemanticDispatchIntent> Committed, ImmutableArray<SemanticModelLoadDiagnostic> Diagnostics);
