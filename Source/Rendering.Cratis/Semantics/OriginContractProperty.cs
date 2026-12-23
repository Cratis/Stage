// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Describes one constructor property in an origin contract.
/// </summary>
/// <param name="Name">The modeled property name.</param>
/// <param name="Kind">The property kind: primitive, concept, enum, composite or collection.</param>
/// <param name="Primitive">The underlying semantic primitive, when applicable.</param>
/// <param name="Type">The qualified CLR name of the declared type, or collection element type, when applicable.</param>
/// <param name="Optional">Whether the property permits absence.</param>
internal sealed record OriginContractProperty(string Name, string Kind, string? Primitive, string? Type, bool Optional)
{
    string? _element;

    /// <summary>Gets the scalar kind of a version 2 collection element.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Element
    {
        get => _element;
        init
        {
            _element = value;
            HasElement = true;
        }
    }

    internal bool HasElement { get; private init; }

    internal OriginContractProperty AsElement() => new(Name, Element!, Primitive, Type, false);
}
