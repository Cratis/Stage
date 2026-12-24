// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Recognizes and decides presence tests: a direct command property compared with null in the condition of a command production (ESM v88).
/// </summary>
/// <remarks>
/// Mirrors Screenplay's internal SemanticPresence. Rendering, selection and execution share it, so they never disagree about what a condition proves.
/// </remarks>
internal static class SemanticPresenceTests
{
    static readonly SemanticConditionOperand _null = new(default, SemanticValue.Null);

    internal static bool IsTest(SemanticComparison comparison) =>
        comparison.Operator is SemanticComparisonOperator.Equal or SemanticComparisonOperator.NotEqual &&
        comparison.Left is { Property.IsSet: true } left &&
        left == new SemanticConditionOperand(left.Property, null) &&
        comparison.Right == _null;

    // An omitted value and an explicit null are both absent. Empty text, false, zero and an empty collection are supplied.
    internal static bool Holds(SemanticComparison comparison, IReadOnlyDictionary<SemanticId, SemanticValue> values) =>
        IsAbsent(comparison.Left.Property, values) == (comparison.Operator == SemanticComparisonOperator.Equal);

    // Omission answers a presence test on an authored input. A generated input without a pinned value is still unknown.
    internal static bool IsAnswered(SemanticComparison comparison, SemanticCommand command) =>
        IsTest(comparison) && !command.Properties.Any(property => property.Id == comparison.Left.Property && property.IsGenerated);

    // An 'or' proves nothing, even when both sides test the same property.
    internal static ImmutableHashSet<SemanticId> Proven(SemanticCondition? condition) => condition switch
    {
        SemanticComparison { Operator: SemanticComparisonOperator.NotEqual } comparison when IsTest(comparison) => [comparison.Left.Property],
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.And } logical => Proven(logical.Left).Union(Proven(logical.Right)),
        _ => []
    };

    // Only a value mapped directly from a proven command property of the same production is known to be supplied.
    internal static bool Narrows(SemanticProducedEvent produced, SemanticExpression source) =>
        source is SemanticResolvedExpression { Root: SemanticExpressionRootKind.Command, Source: SemanticExpressionSourceKind.Property } property &&
        Proven(produced.When).Contains(property.Target);

    static bool IsAbsent(SemanticId property, IReadOnlyDictionary<SemanticId, SemanticValue> values) =>
        values.GetValueOrDefault(property) is null or SemanticNullValue;
}
