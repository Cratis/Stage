// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Execution;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Finds authorization that depends on policies reading recorded state, which can only be decided against the current world.
/// </summary>
internal static class SemanticRecordedStatePolicies
{
    /// <summary>
    /// The reason Screenplay gives when it denies a caller. It does not say whether an instance is missing or holds something else.
    /// </summary>
    internal const string DeniedReason = "Caller is not authorized.";

    /// <summary>
    /// Says whether an authorization refers to a policy that reads recorded state.
    /// </summary>
    /// <param name="authorization">The authorization.</param>
    /// <param name="application">The application that declares the policies.</param>
    /// <returns>Whether any policy it refers to reads recorded state.</returns>
    internal static bool AreUsedBy(SemanticAuthorization? authorization, SemanticApplication application) => ReadModelsOf(authorization, application).Any();

    /// <summary>
    /// Finds the read models an authorization is decided from.
    /// </summary>
    /// <param name="authorization">The authorization.</param>
    /// <param name="application">The application that declares the policies.</param>
    /// <returns>The read models its policies read; empty when it depends on the caller alone.</returns>
    internal static IEnumerable<SemanticId> ReadModelsOf(SemanticAuthorization? authorization, SemanticApplication application) => authorization switch
    {
        SemanticPolicyReference reference => application.Policies
            .Where(policy => policy.Name == reference.Name && !policy.Reads.IsDefaultOrEmpty)
            .SelectMany(policy => policy.Reads)
            .Select(read => read.ReadModel),
        SemanticLogicalAuthorization logical => ReadModelsOf(logical.Left, application).Concat(ReadModelsOf(logical.Right, application)),
        _ => []
    };

    /// <summary>
    /// Says whether Stage computes every read model a graph query's policies read. One it does not compute looks empty, which would deny callers it should allow.
    /// </summary>
    /// <param name="query">The graph query.</param>
    /// <param name="plan">The execution plan.</param>
    /// <param name="bodies">The implementations Stage can run, if any.</param>
    /// <returns>Whether the state can be relied on.</returns>
    internal static bool AreComputable(SemanticGraphQuery query, SemanticExecutionPlan plan, SemanticBodyExecution? bodies)
    {
        SemanticId[] readModels = [.. ReadModelsOf(query.Authorization, plan.Model.Application)];
        return readModels.All(readModel => SemanticPlanAdmission.Check(plan, readModel) is null) &&
            SemanticImplementationReach.ForWorld(plan, readModels, bodies) is null;
    }

    /// <summary>
    /// Decides a graph query's authorization from the instances recorded for the read models its policies read.
    /// </summary>
    /// <param name="query">The graph query.</param>
    /// <param name="plan">The execution plan.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="arguments">The argument values the query is run with.</param>
    /// <param name="recorded">The instances. An instance that is not among them is missing, so the policy denies.</param>
    /// <returns>The decision.</returns>
    internal static SemanticGraphAccess Decide(
        SemanticGraphQuery query,
        SemanticExecutionPlan plan,
        SemanticCaller caller,
        IReadOnlyDictionary<string, SemanticValue> arguments,
        ImmutableArray<SemanticReadModelInstance> recorded) =>
        Classify(query, SemanticGraphQueryAuthorization.Refusal(query, plan, caller, arguments, recorded));

    /// <summary>
    /// Decides a graph query's authorization when no recorded state is available. What the caller alone settles is still decided; the rest is undecided.
    /// </summary>
    /// <param name="query">The graph query.</param>
    /// <param name="plan">The execution plan.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="arguments">The argument values the query is run with.</param>
    /// <returns>The decision.</returns>
    internal static SemanticGraphAccess DecideWithoutState(
        SemanticGraphQuery query,
        SemanticExecutionPlan plan,
        SemanticCaller caller,
        IReadOnlyDictionary<string, SemanticValue> arguments) =>
        Classify(query, SemanticGraphQueryAuthorization.Refusal(query, plan, caller, arguments));

    /// <summary>
    /// Describes why the authorization of a graph query is not supported.
    /// </summary>
    /// <param name="query">The graph query.</param>
    /// <returns>The details.</returns>
    internal static string UndecidedDetails(SemanticGraphQuery query) =>
        $"Graph query '{query.Name}' is authorized by a policy that could not be decided. Its recorded state could not be read, or it needs an implementation Stage cannot run.";

    // Anything but the two outcomes Screenplay states exactly is undecided, so a new or reworded reason never lets a caller in.
    static SemanticGraphAccess Classify(SemanticGraphQuery query, string? refusal) => refusal switch
    {
        null => new SemanticGraphAccess.Allowed(),
        DeniedReason => new SemanticGraphAccess.Denied(),
        _ => new SemanticGraphAccess.Undecided(UndecidedDetails(query))
    };
}
