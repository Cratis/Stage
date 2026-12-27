// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Semantics;

[SuppressMessage("Design", "MA0182", Justification = "Used by the Stage engine, the host, the specifications and the Cratis renderer through InternalsVisibleTo.")]
internal static class SemanticCallerUserName
{
    internal const string FixtureRefusal = "A given caller's userName needs an authenticated caller and a non-blank value when a policy uses $identity.userName.";
    internal const string LiveNarrowingRefusal = "An observable query cannot narrow its rows by a policy that uses $identity.userName.";

    internal static bool IsUsable(SemanticCaller caller) => caller.Authenticated && !string.IsNullOrWhiteSpace(caller.UserName);

    internal static bool Uses(SemanticAuthorization? authorization, SemanticApplication application) => authorization switch
    {
        SemanticPolicyReference reference => application.Policies.Any(policy => policy.Name == reference.Name && UsesCallerUserName(policy.Condition)),
        SemanticLogicalAuthorization logical => Uses(logical.Left, application) || Uses(logical.Right, application),
        _ => false
    };

    internal static bool Uses(SemanticKeyedQuery query, SemanticApplication application) =>
        Uses(query.Authorization, application) || Uses(query.Narrowing, application);

    internal static bool RefusesLiveNarrowing(SemanticKeyedQuery query, SemanticApplication application) =>
        query.Delivery == SemanticQueryDelivery.Live && Uses(query.Narrowing, application);

    internal static bool RefusesGraphFixture(SemanticApplication application, SemanticGraphSpecification specification) =>
        HasUnusableFixture(specification.GivenCaller) && specification.ThenQueries.Any(expectation =>
            application.GraphQueries.Any(query => query.Name == expectation.Query && Uses(query.Authorization, application)));

    internal static bool RefusesFixture(
        SemanticSpecification specification,
        SemanticApplication application,
        IReadOnlyDictionary<SemanticId, SemanticCommand> commands,
        IReadOnlyDictionary<SemanticId, SemanticKeyedQuery> queries) =>
        HasUnusableFixture(specification.GivenCaller) &&
        ((specification.When is { } action && Uses(commands.GetValueOrDefault(action.Command)?.Authorization, application)) ||
         specification.ThenQueries.Any(result => queries.TryGetValue(result.Query, out var query) && Uses(query, application)));

    internal static bool UsesCallerUserName(SemanticPolicyCondition condition) => condition switch
    {
        SemanticStatePolicyCondition state => UsesCallerUserName(state.Condition),
        SemanticNotPolicyCondition not => UsesCallerUserName(not.Operand),
        SemanticLogicalPolicyCondition logical => UsesCallerUserName(logical.Left) || UsesCallerUserName(logical.Right),
        _ => false
    };

    internal static bool HasMixedOperand(SemanticPolicyCondition condition) => condition switch
    {
        SemanticStatePolicyCondition state => HasMixedOperand(state.Condition),
        SemanticNotPolicyCondition not => HasMixedOperand(not.Operand),
        SemanticLogicalPolicyCondition logical => HasMixedOperand(logical.Left) || HasMixedOperand(logical.Right),
        _ => false
    };

    static bool HasUnusableFixture(SemanticCaller? caller) => caller is { UserName: not null } && !IsUsable(caller);

    static bool UsesCallerUserName(SemanticCondition condition) => condition switch
    {
        SemanticComparison comparison => comparison.Left.CallerUserName || comparison.Right.CallerUserName,
        SemanticLogicalCondition logical => UsesCallerUserName(logical.Left) || UsesCallerUserName(logical.Right),
        _ => false
    };

    static bool HasMixedOperand(SemanticCondition condition) => condition switch
    {
        SemanticComparison comparison => Mixed(comparison.Left) || Mixed(comparison.Right),
        SemanticLogicalCondition logical => HasMixedOperand(logical.Left) || HasMixedOperand(logical.Right),
        _ => false
    };

    static bool Mixed(SemanticConditionOperand operand) => operand.CallerUserName && operand != new SemanticConditionOperand(default, null) { CallerUserName = true };
}
