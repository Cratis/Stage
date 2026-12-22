// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Execution;

/// <summary>The compiled bindings for a workflow compute body.</summary>
/// <param name="Workflow">The bound workflow.</param>
/// <param name="Node">The bound workflow node.</param>
/// <param name="HasTrigger">Whether the wrapper expects an event payload.</param>
/// <param name="Earlier">The earlier result fields flattened onto the wrapper.</param>
/// <param name="Outlets">The declared outlets.</param>
/// <param name="Returns">The declared returned fields, in order.</param>
public sealed record BodyComputeShape(
    string Workflow,
    string Node,
    bool HasTrigger,
    ImmutableArray<BodyComputeInput> Earlier,
    ImmutableArray<string> Outlets,
    ImmutableArray<BodyComputeReturn> Returns)
{
    /// <summary>Gets whether whole numbers use the ESM v8 signed 64-bit range rather than the legacy 32-bit range.</summary>
    public bool UsesLongWholeNumbers { get; init; }

    /// <summary>Gets the concepts reachable from the return fields, keyed by semantic id.</summary>
    public ImmutableDictionary<string, BodyComputeConcept> Concepts { get; init; } = ImmutableDictionary.Create<string, BodyComputeConcept>();

    /// <summary>Gets reachable composite types keyed by semantic id, each with its member types keyed by property id.</summary>
    public ImmutableDictionary<string, ImmutableDictionary<string, SemanticTypeReference>> Composites { get; init; } = ImmutableDictionary.Create<string, ImmutableDictionary<string, SemanticTypeReference>>();
}

/// <summary>A workflow compute return field and its declared model type.</summary>
/// <param name="Name">The authored field name.</param>
/// <param name="Type">The portable Screenplay type reference.</param>
public sealed record BodyComputeReturn(string Name, SemanticTypeReference Type);

/// <summary>The wire representation of a concept reachable from a compute return.</summary>
/// <param name="Underlying">The concept's underlying primitive.</param>
/// <param name="Values">The authored values for an enum concept, empty otherwise.</param>
public sealed record BodyComputeConcept(SemanticPrimitiveType Underlying, ImmutableArray<string> Values);
