// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Specifications.Comparison;

internal static class SemanticRunQueries
{
    internal static SemanticRunProjections.Projected[] Select(
        SemanticExecutionPlan plan,
        SemanticSpecificationQueryResult assertion,
        IEnumerable<SemanticRunProjections.Projected> projected,
        SemanticSpecification? specification = null)
    {
        var query = plan.Queries[assertion.Query];

        return SemanticRunQueryTones.Decorate(plan, query, specification, [.. projected.Where(row => row.ReadModel == query.ReadModel &&
            (!query.KeyParts.IsDefaultOrEmpty && query.KeyParts.Length > 1
                ? SemanticExpectationComparer.AreEqual(row.Key, assertion.Key)
                : query.KeyProperty is null || Matches(row, query.KeyProperty.Value, assertion.Key)) &&
            assertion.Filters.All(filter => Matches(row, query.Filters.Single(candidate => candidate.Id == filter.Filter), filter.Value)))]);
    }

    // Screenplay's condition evaluator keeps its case-folding inputs internal, so the same search rules are applied here:
    // empty text matches every row, text folds to invariant lower case and compares ordinally, and a missing property never matches.
    static bool Matches(SemanticRunProjections.Projected row, SemanticQueryFilter filter, SemanticValue value) =>
        filter.Match is not { } match
            ? Matches(row, filter.Property, value)
            : value is SemanticTextValue { Value.Length: 0 } || Search(match, filter, row, value);

    static bool Search(SemanticCondition condition, SemanticQueryFilter filter, SemanticRunProjections.Projected row, SemanticValue argument) => condition switch
    {
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.And } logical => Search(logical.Left, filter, row, argument) && Search(logical.Right, filter, row, argument),
        SemanticLogicalCondition logical => Search(logical.Left, filter, row, argument) || Search(logical.Right, filter, row, argument),
        SemanticComparison comparison => (Resolve(comparison.Left, filter, row, argument), Resolve(comparison.Right, filter, row, argument)) is (SemanticTextValue text, SemanticTextValue part) &&
            (comparison.Operator == SemanticComparisonOperator.StartsWith
                ? text.Value.ToLowerInvariant().StartsWith(part.Value.ToLowerInvariant(), StringComparison.Ordinal)
                : text.Value.ToLowerInvariant().Contains(part.Value.ToLowerInvariant(), StringComparison.Ordinal)),
        _ => false
    };

    static SemanticValue Resolve(SemanticConditionOperand operand, SemanticQueryFilter filter, SemanticRunProjections.Projected row, SemanticValue argument) =>
        operand.Value ?? (operand.Property == filter.Id
            ? argument
            : row.Values.FirstOrDefault(candidate => candidate.TargetProperty == operand.Property)?.Value ?? SemanticValue.Null);

    static bool Matches(SemanticRunProjections.Projected row, SemanticId property, SemanticValue value) =>
        row.Values.Any(candidate => candidate.TargetProperty == property && SemanticExpectationComparer.AreEqual(candidate.Value, value));
}
