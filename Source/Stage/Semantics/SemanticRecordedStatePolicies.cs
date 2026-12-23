// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Finds authorization that depends on policies reading recorded state, which can only be decided against the current world.
/// </summary>
internal static class SemanticRecordedStatePolicies
{
    /// <summary>
    /// Says whether an authorization refers to a policy that reads recorded state.
    /// </summary>
    /// <param name="authorization">The authorization.</param>
    /// <param name="application">The application that declares the policies.</param>
    /// <returns>Whether any policy it refers to reads recorded state.</returns>
    internal static bool AreUsedBy(SemanticAuthorization? authorization, SemanticApplication application) => authorization switch
    {
        SemanticPolicyReference reference => application.Policies.Any(policy => policy.Name == reference.Name && !policy.Reads.IsDefaultOrEmpty),
        SemanticLogicalAuthorization logical => AreUsedBy(logical.Left, application) || AreUsedBy(logical.Right, application),
        _ => false
    };

    /// <summary>
    /// Says why a graph query's authorization cannot be decided for a caller. Screenplay gives the policies of a graph query no recorded state, so
    /// a policy that reads it denies everyone. The refusal applies only when that policy is what keeps the caller out.
    /// </summary>
    /// <param name="query">The graph query.</param>
    /// <param name="plan">The execution plan.</param>
    /// <param name="caller">The caller that was not allowed to run the query.</param>
    /// <param name="arguments">The argument values the query is run with.</param>
    /// <returns>Why the authorization cannot be decided, or null when the caller is denied whatever the recorded state says.</returns>
    internal static string? UndecidedReason(
        SemanticGraphQuery query,
        SemanticExecutionPlan plan,
        SemanticCaller caller,
        IReadOnlyDictionary<string, SemanticValue> arguments)
    {
        var application = plan.Model.Application;
        if (!AreUsedBy(query.Authorization, application)) return null;
        var rest = WithoutRecordedState(query.Authorization!, application);

        return rest is null || SemanticGraphQueryAuthorization.Refusal(query with { Authorization = rest }, plan, caller, arguments) is null ? GraphQueryDetails(query) : null;
    }

    /// <summary>
    /// Describes why the authorization of a graph query is not supported.
    /// </summary>
    /// <param name="query">The graph query.</param>
    /// <returns>The details.</returns>
    internal static string GraphQueryDetails(SemanticGraphQuery query) =>
        $"Graph query '{query.Name}' is authorized by a policy that reads recorded state, which is not supported for graph queries.";

    // What the caller must satisfy even when every policy that reads recorded state allows it; null when nothing is left to satisfy.
    static SemanticAuthorization? WithoutRecordedState(SemanticAuthorization authorization, SemanticApplication application)
    {
        if (!AreUsedBy(authorization, application)) return authorization;
        if (authorization is not SemanticLogicalAuthorization logical) return null;

        var left = WithoutRecordedState(logical.Left, application);
        var right = WithoutRecordedState(logical.Right, application);
        if (left is not null && right is not null) return logical with { Left = left, Right = right };

        return logical.Operator == SemanticLogicalOperator.And ? left ?? right : null;
    }
}
