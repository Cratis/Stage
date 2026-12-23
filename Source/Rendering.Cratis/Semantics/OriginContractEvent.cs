// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Describes one public event in a version 1 origin contract.
/// </summary>
/// <param name="Id">The Chronicle event type id.</param>
/// <param name="Generation">The Chronicle event type generation.</param>
/// <param name="Type">The qualified CLR name.</param>
/// <param name="Shape">The lowercase SHA-256 of the canonical constructor property list, not a signature.</param>
/// <param name="Properties">The properties in constructor order.</param>
internal sealed record OriginContractEvent(string Id, uint Generation, string Type, string Shape, ImmutableArray<OriginContractProperty> Properties);
