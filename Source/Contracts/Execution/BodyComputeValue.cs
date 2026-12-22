// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;

namespace Cratis.Stage.Contracts.Execution;

/// <summary>A named portable compute value.</summary>
/// <param name="Name">The declared name.</param>
/// <param name="Value">The tagged value.</param>
public sealed record BodyComputeValue(string Name, JsonElement Value);
