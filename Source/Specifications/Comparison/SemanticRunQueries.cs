// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Specifications.Commands;

namespace Cratis.Stage.Specifications.Comparison;

internal static class SemanticRunQueries
{
    internal static SemanticValue? ResolveCallerKey(SemanticQueryArgumentSource source, SemanticCaller? caller)
    {
        if (caller is not { Authenticated: true }) return null;
        var value = source switch
        {
            SemanticQueryArgumentSource.IdentityId => caller.Id,
            SemanticQueryArgumentSource.IdentityUserName => caller.UserName,
            _ => null
        };
        return string.IsNullOrEmpty(value) ? null : SemanticValue.Text(value);
    }

    internal static SemanticRunProjections.Projected[] Select(
        SemanticExecutionPlan plan,
        SemanticSpecificationQueryResult assertion,
        IEnumerable<SemanticRunProjections.Projected> projected,
        SemanticSpecification? specification = null)
    {
        var query = plan.Queries[assertion.Query];

        var rows = NarrowByCallerUserName(plan, query, specification?.GivenCaller, projected);
        return SemanticRunQueryTones.Apply(plan, query, specification, [.. rows.Where(row => row.ReadModel == query.ReadModel &&
            (!query.KeyParts.IsDefaultOrEmpty && query.KeyParts.Length > 1
                ? SemanticExpectationComparer.AreEqual(row.Key, assertion.Key)
                : query.KeyProperty is null || Matches(row, query.KeyProperty.Value, assertion.Key)) &&
            assertion.Filters.All(filter => Matches(row, query.Filters.Single(candidate => candidate.Id == filter.Filter), filter.Value)))]);
    }

    static IEnumerable<SemanticRunProjections.Projected> NarrowByCallerUserName(
        SemanticExecutionPlan plan,
        SemanticKeyedQuery query,
        SemanticCaller? caller,
        IEnumerable<SemanticRunProjections.Projected> projected)
    {
        var application = plan.Model.Application;
        if (query.Narrowing is not { } reference || !SemanticCallerUserName.Uses(reference, application)) return projected;
        if (caller is null || !SemanticCallerUserName.IsUsable(caller) || query.Delivery != SemanticQueryDelivery.Snapshot) return [];

        var policy = application.Policies.Single(candidate => candidate.Name == reference.Name);
        var world = projected.ToLookup(row => row.ReadModel);
        return world[query.ReadModel].Where(row => SemanticPolicyEvaluator.AllowsNarrowedRow(
            query, plan, policy, reference, caller, Instance(row), model => world[model].Select(Instance)));
    }

    static SemanticReadModelInstance Instance(SemanticRunProjections.Projected row) => new(row.ReadModel, row.Key, row.Values);

    // Empty text leaves the query unconstrained. Screenplay keeps its case-folding inputs internal, so only scalar text search folds here.
    static bool Matches(SemanticRunProjections.Projected row, SemanticQueryFilter filter, SemanticValue value) =>
        filter.Match is not { } match
            ? Matches(row, filter.Property, value)
            : value is SemanticTextValue { Value.Length: 0 } || Search(match, filter, row, value);

    static bool Search(SemanticCondition condition, SemanticQueryFilter filter, SemanticRunProjections.Projected row, SemanticValue argument) => condition switch
    {
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.And } logical => Search(logical.Left, filter, row, argument) && Search(logical.Right, filter, row, argument),
        SemanticLogicalCondition logical => Search(logical.Left, filter, row, argument) || Search(logical.Right, filter, row, argument),
        SemanticComparison comparison => Compare(comparison, Resolve(comparison.Left, filter, row, argument), Resolve(comparison.Right, filter, row, argument)),
        _ => false
    };

    static bool Compare(SemanticComparison comparison, SemanticValue left, SemanticValue right) => (left, right) switch
    {
        (SemanticArrayValue, _) => SemanticConditionEvaluator.Evaluate(
            comparison with { Left = comparison.Left with { Property = default, Value = left }, Right = new(default, right) },
            ImmutableDictionary<SemanticId, SemanticValue>.Empty),
        (SemanticTextValue text, SemanticTextValue part) => comparison.Operator == SemanticComparisonOperator.StartsWith
            ? text.Value.ToLowerInvariant().StartsWith(part.Value.ToLowerInvariant(), StringComparison.Ordinal)
            : text.Value.ToLowerInvariant().Contains(part.Value.ToLowerInvariant(), StringComparison.Ordinal),
        _ => false
    };

    static SemanticValue Resolve(SemanticConditionOperand operand, SemanticQueryFilter filter, SemanticRunProjections.Projected row, SemanticValue argument) =>
        operand.Value ?? (operand.Property == filter.Id
            ? argument
            : row.Values.FirstOrDefault(candidate => candidate.TargetProperty == operand.Property)?.Value ?? SemanticValue.Null);

    static bool Matches(SemanticRunProjections.Projected row, SemanticId property, SemanticValue value) =>
        row.Values.Any(candidate => candidate.TargetProperty == property && SemanticExpectationComparer.AreEqual(candidate.Value, value));
}
