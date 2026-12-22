// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis;

/// <summary>
/// Supplies an origin's public event contract without requiring the planner to read any files.
/// </summary>
/// <param name="ProjectPath">The origin contracts project path, relative to the final consumer project file's directory, using forward slashes.</param>
/// <param name="Manifest">The text of the origin contracts manifest.</param>
public sealed record OriginContractsImport(string ProjectPath, string Manifest);
