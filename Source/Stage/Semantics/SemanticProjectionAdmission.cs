// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics.Projections;

namespace Cratis.Stage.Semantics;

// Replay keeps all facts and all other behavior. Refused projections are removed from a
// separate plan; live admission always uses the original plan.
internal static class SemanticProjectionAdmission
{
    static readonly ConditionalWeakTable<SemanticExecutionPlan, SemanticExecutionPlan> _replayPlans = [];
    static readonly ConditionalWeakTable<SemanticExecutionPlan, Dictionary<SemanticId, string>> _literalRefusals = [];

    internal static SemanticExecutionPlan ForReplay(SemanticExecutionPlan plan) =>
        _replayPlans.GetValue(plan, CreateReplayPlan);

    internal static SemanticUnsupportedCapability? CheckProductions(SemanticExecutionPlan plan, SemanticId artifact)
    {
        IEnumerable<SemanticId> initial;
        if (plan.Commands.TryGetValue(artifact, out var command))
        {
            initial = command.Produces.Select(produced => produced.EventContract);
        }
        else if (plan.Reactions.FirstOrDefault(candidate => candidate.Id == artifact) is { } reaction)
        {
            initial = SemanticRunReactionAdmission.Productions(plan, reaction);
        }
        else
        {
            return null;
        }

        var projections = Unadmitted(plan);
        if (projections.Length == 0) return null;

        var events = SemanticRunReactionAdmission.ProductionClosure(plan, initial);
        var projection = projections.FirstOrDefault(candidate => events.Any(@event => Observes(candidate, @event)));
        return projection is null ? null : new(
            StageExecutionCapability.Projection,
            artifact.ToString(),
            LiteralRefusals(plan).TryGetValue(projection.Id, out var reason)
                ? $"{reason}; this artifact's productions reach it."
                : $"STAGE-PLAN-004: Projection '{projection.Name}' was not admitted by scoped execution-plan compilation; this artifact's productions reach it.");
    }

    internal static IReadOnlyDictionary<SemanticId, string> LiteralRefusals(SemanticExecutionPlan plan) =>
        _literalRefusals.GetValue(plan, FindLiteralRefusals);

    internal static string? LiteralRefusalFor(SemanticExecutionPlan plan, SemanticId artifact, SemanticId readModel)
    {
        var refusals = LiteralRefusals(plan);
        return refusals.GetValueOrDefault(artifact) ??
            refusals.FirstOrDefault(refusal => plan.Projections[refusal.Key].ReadModel == readModel).Value;
    }

    static Dictionary<SemanticId, string> FindLiteralRefusals(SemanticExecutionPlan plan)
    {
        var context = new SemanticApplicationContext(plan);
        var refusals = new Dictionary<SemanticId, string>();
        foreach (var projection in plan.Projections.Values.OrderBy(projection => projection.Id.ToString(), StringComparer.Ordinal))
        {
            if (projection.Scope is not { } scope || !plan.ReadModels.TryGetValue(projection.ReadModel, out var readModel))
            {
                continue;
            }

            if (SemanticScopedProjectionSupport.LiteralTotalRejection(scope, context, readModel.Properties) is { } reason)
            {
                refusals.Add(projection.Id, $"STAGE-ESM-017: Projection '{projection.Name}' cannot execute: {reason}");
            }
        }

        return refusals;
    }

    static SemanticProjection[] Unadmitted(SemanticExecutionPlan plan) =>
        [.. SemanticPlanAdmission.Compilation(plan).UnselectedIssues.Select(issue => issue.Artifact)
            .Union(LiteralRefusals(plan).Keys).Where(plan.Projections.ContainsKey)
            .OrderBy(id => id.ToString(), StringComparer.Ordinal).Select(id => plan.Projections[id])];

    static bool Observes(SemanticProjection projection, SemanticId @event) =>
        projection.Transitions.Any(transition => transition.EventContract == @event) ||
        (projection.Scope is { } scope && Observes(scope, @event));

    static bool Observes(SemanticProjectionScope scope, SemanticId @event) =>
        scope.Every is not null || scope.From.Any(from => from.EventContract == @event) ||
        scope.Joins.Any(join => join.EventContract == @event) ||
        scope.Removals.Any(removal => removal.EventContract == @event) ||
        scope.JoinRemovals.Any(removal => removal.EventContract == @event) ||
        scope.Children.Any(child => Observes(child.Scope, @event)) ||
        scope.Nested.Any(nested => Observes(nested.Scope, @event));

    static SemanticExecutionPlan CreateReplayPlan(SemanticExecutionPlan plan)
    {
        var excluded = Unadmitted(plan).Select(projection => projection.Id).ToHashSet();
        if (excluded.Count == 0 || !SemanticPlanAdmission.Compilation(plan).Success) return plan;

        var application = plan.Model.Application with
        {
            Modules = [.. plan.Model.Application.Modules.Select(module => module with
            {
                Features = [.. module.Features.Select(feature => WithoutProjections(feature, excluded))]
            })]
        };
        var model = ExecutableSemanticModel.Create(plan.Model.LanguageVersion, plan.Model.SemanticVersion, application);
        var compiled = SemanticExecutionPlan.Compile(model, []);
        if (!compiled.Success)
        {
            throw new InvalidSemanticContract(string.Join("; ", compiled.Issues.Select(issue => issue.Details)));
        }
        return compiled.Plan!;
    }

    static SemanticFeature WithoutProjections(SemanticFeature feature, HashSet<SemanticId> excluded) => feature with
    {
        Features = [.. feature.Features.Select(child => WithoutProjections(child, excluded))],
        Slices = [.. feature.Slices.Select(slice => slice with
        {
            Projections = [.. slice.Projections.Where(projection => !excluded.Contains(projection.Id))]
        })]
    };
}
