// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace Cratis.Stage.Contracts.Execution;

/// <summary>The successful wire reply for a compute request.</summary>
/// <param name="Outlet">The declared outlet chosen by the body.</param>
/// <param name="Returned">The tagged values, in declaration order.</param>
public sealed record BodyComputeReply(string Outlet, ImmutableArray<BodyComputeValue> Returned);
