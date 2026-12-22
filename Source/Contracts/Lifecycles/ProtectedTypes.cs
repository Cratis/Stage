// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Lifecycles;

/// <summary>Finds types that carry personal data or secrets, directly or through a composite.</summary>
internal static class ProtectedTypes
{
    internal static bool Any(SemanticApplication application, IEnumerable<SemanticTypeReference> types)
    {
        var visited = new HashSet<SemanticId>();
        return types.Any(IsProtected);

        bool IsProtected(SemanticTypeReference type) => type.Kind switch
        {
            SemanticTypeReferenceKind.Concept => application.Concepts.Single(concept => concept.Id == type.Target).Compliance is not null,
            SemanticTypeReferenceKind.CompositeType when visited.Add(type.Target) =>
                application.Types.Single(composite => composite.Id == type.Target).Properties.Any(property => IsProtected(property.Type)),
            _ => false
        };
    }
}
