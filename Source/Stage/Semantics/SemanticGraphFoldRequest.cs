// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Represents the rows to read from the runtime's own fold when a caller is allowed to run a graph query.
/// </summary>
/// <param name="Query">The query to read, without the conditions whose arguments the caller left out.</param>
/// <param name="Arguments">The arguments the caller supplied, as text.</param>
internal sealed record SemanticGraphFoldRequest(SemanticGraphQuery Query, IReadOnlyDictionary<string, string?> Arguments);
