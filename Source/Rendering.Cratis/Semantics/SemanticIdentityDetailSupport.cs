// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Identifies identity detail reads shared by rendering, naming and execution.</summary>
internal static class SemanticIdentityDetailSupport
{
    internal const string ErrorType = "IdentityDetailUnavailable";

    internal static bool Uses(SemanticCommand command) => command.Produces.Any(produced => Mappings(produced).Any());

    internal static IEnumerable<SemanticIdentityDetailExpression> Mappings(SemanticProducedEvent produced) =>
        produced.Mappings.Select(mapping => mapping.Source).OfType<SemanticIdentityDetailExpression>();
}
