// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Semantics;

public sealed record SemanticGraphReadBack(string Name, ImmutableArray<SemanticGraphNodeReadBack> Nodes, ImmutableArray<SemanticGraphEdgeReadBack> Edges);

public sealed record SemanticGraphNodeReadBack(string Label, string Key, ImmutableSortedDictionary<string, SemanticValue> Properties);

public sealed record SemanticGraphEdgeReadBack(string Type, string Source, string Target, string? Identity, ImmutableSortedDictionary<string, SemanticValue> Properties);
