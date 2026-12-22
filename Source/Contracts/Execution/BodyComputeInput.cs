// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Contracts.Execution;

/// <summary>A wrapper member bound to one earlier node result.</summary>
/// <param name="Member">The wrapper member.</param>
/// <param name="Node">The earlier node.</param>
/// <param name="Field">The declared field.</param>
public sealed record BodyComputeInput(string Member, string Node, string Field);
