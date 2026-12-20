// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Semantics;

public interface ISemanticGraphs
{
    Task<SemanticGraphReadBack?> Graph(string name);

    Task<IReadOnlyList<Dictionary<string, SemanticValue>>?> Query(SemanticGraphQuery query, IReadOnlyDictionary<string, string?> arguments);
}
