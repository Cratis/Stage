// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace Cratis.Stage.Contracts.Execution;

/// <summary>The compiled bindings for a workflow compute body.</summary>
/// <param name="Workflow">The bound workflow.</param>
/// <param name="Node">The bound workflow node.</param>
/// <param name="HasTrigger">Whether the wrapper expects an event payload.</param>
/// <param name="Earlier">The earlier result fields flattened onto the wrapper.</param>
/// <param name="Outlets">The declared outlets.</param>
/// <param name="Returns">The declared returned field names, in order.</param>
public sealed record BodyComputeShape(
    string Workflow,
    string Node,
    bool HasTrigger,
    ImmutableArray<BodyComputeInput> Earlier,
    ImmutableArray<string> Outlets,
    ImmutableArray<string> Returns);
