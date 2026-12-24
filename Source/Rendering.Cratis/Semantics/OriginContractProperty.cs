// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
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
    ImmutableArray<string> _compliance;

    /// <summary>Gets the scalar kind of a collection element, present from version 2.</summary>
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

    /// <summary>Gets the version 3 markings of the value or collection element, empty when not marked.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<string> Compliance
    {
        get => _compliance;
        init
        {
            _compliance = value;
            HasCompliance = true;
        }
    }

    internal bool HasElement { get; private init; }
    internal bool HasCompliance { get; private init; }

    internal OriginContractProperty AsElement()
    {
        var element = new OriginContractProperty(Name, Element!, Primitive, Type, false);
        return HasCompliance ? element with { Compliance = Compliance } : element;
    }
}
