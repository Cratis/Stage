// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Semantics;

/// <summary>
/// A suffix of the event log read back as facts.
/// </summary>
/// <param name="Facts">The facts the suffix holds; records that are not facts are skipped.</param>
/// <param name="Records">The number of records the suffix covered.</param>
internal sealed record SemanticLogSuffix(ImmutableArray<SemanticFact> Facts, ulong Records);
