// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Execution;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

internal sealed partial class SemanticApplicationContext
{
    internal WorkerSourceMapping? WorkerSources { get; init; }

    internal string WorkerTree(int index, string fallback = "") => WorkerSources is { } mapping ? Path.Combine(mapping.Cache, $"unit-{index}.cs") : fallback;

    internal CSharpCodeBuilder WorkerAnalysisBuilder() => new() { SourceLines = WorkerSources is null ? null : SourceLines };
}
