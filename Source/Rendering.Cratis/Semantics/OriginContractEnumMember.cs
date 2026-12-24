// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Describes a CLR enum member and its effective number.</summary>
/// <param name="Name">The PascalCase CLR name.</param>
/// <param name="Value">The effective number.</param>
internal sealed record OriginContractEnumMember(string Name, int Value);
