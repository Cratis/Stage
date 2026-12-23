// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Identifies caller identity reads shared by rendering, naming and execution.</summary>
internal static class SemanticIdentityDetailSupport
{
    internal const string ErrorType = "IdentityDetailUnavailable";

    internal static bool Uses(SemanticCommand command) => command.Produces.Any(produced => Mappings(produced).Any());

    internal static bool UsesCausedBy(SemanticCommand command) =>
        command.Produces.Any(produced => produced.Mappings.Any(mapping => IsCausedBy(mapping.Source)));

    internal static bool ReadsCaller(SemanticCommand command) => Uses(command) || UsesCausedBy(command);

    internal static bool IsCausedBy(SemanticExpression source) => source is SemanticEventContextExpression
    {
        Value: SemanticEventContextValueKind.CausedBySubject or SemanticEventContextValueKind.CausedByName or SemanticEventContextValueKind.CausedByUserName
    };

    // The authored spelling is lost after binding, so a message names both.
    internal static string MemberName(SemanticEventContextValueKind kind) => kind switch
    {
        SemanticEventContextValueKind.CausedBySubject => "$identity.id ($context.causedBy.subject)",
        SemanticEventContextValueKind.CausedByName => "$identity.name ($context.causedBy.name)",
        SemanticEventContextValueKind.CausedByUserName => "$identity.userName ($context.causedBy.userName)",
        _ => kind.ToString()
    };

    internal static IEnumerable<SemanticIdentityDetailExpression> Mappings(SemanticProducedEvent produced) =>
        produced.Mappings.Select(mapping => mapping.Source).OfType<SemanticIdentityDetailExpression>();
}
