// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Describes a named version 2 enum or composite without nesting definitions.</summary>
/// <param name="Type">The qualified CLR name.</param>
/// <param name="Kind">The definition kind.</param>
/// <param name="Members">The enum members in declaration order.</param>
/// <param name="Properties">The composite properties in constructor order.</param>
/// <param name="Shape">The digest of the kind, members and properties.</param>
internal sealed record OriginContractDefinition(
    string Type,
    string Kind,
    ImmutableArray<OriginContractEnumMember> Members,
    ImmutableArray<OriginContractProperty> Properties,
    string Shape)
{
    internal static OriginContractDefinition Create(string type, string kind, ImmutableArray<OriginContractEnumMember> members, ImmutableArray<OriginContractProperty> properties) =>
        new(type, kind, members, properties, Digest(kind, members, properties));

    internal bool HasValidShape() => Shape == Digest(Kind, Members, Properties);

    static string Digest(string kind, ImmutableArray<OriginContractEnumMember> members, ImmutableArray<OriginContractProperty> properties) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { kind, members, properties }, OriginContractsManifest.StrictJson)));
}
