// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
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

    internal static SemanticUnsupportedCapability? CheckProductions(SemanticExecutionPlan plan, SemanticId artifact, bool includeLiteralRefusals)
    {
        var initial = InitialProductions(plan, artifact);
        if (initial is null) return null;

        var unselected = UnselectedProjections(plan).ToArray();
        var literals = includeLiteralRefusals ? LiteralRefusals(plan) : ImmutableDictionary<SemanticId, string>.Empty;
        if (unselected.Length == 0 && literals.Count == 0) return null;

        var events = SemanticRunReactionAdmission.ProductionClosure(plan, initial);
        bool Reaches(SemanticId projection) => events.Any(@event => Observes(plan.Projections[projection], @event));

        // Preserve the scoped compiler's refusal before checking Stage's additional literal restrictions.
        var firstUnselected = unselected.OrderBy(id => id.ToString(), StringComparer.Ordinal).FirstOrDefault(Reaches);
        if (firstUnselected.IsSet)
        {
            var name = plan.Projections[firstUnselected].Name;
            return new(StageExecutionCapability.Projection, artifact.ToString(), $"STAGE-PLAN-004: Projection '{name}' was not admitted by scoped execution-plan compilation; this artifact's productions reach it.");
        }

        var firstLiteral = literals.Keys.OrderBy(id => id.ToString(), StringComparer.Ordinal).FirstOrDefault(Reaches);
        return firstLiteral.IsSet
            ? new(StageExecutionCapability.Projection, artifact.ToString(), $"{literals[firstLiteral]}; this artifact's productions reach it.")
            : null;
    }

    internal static IReadOnlyDictionary<SemanticId, string> LiteralRefusals(SemanticExecutionPlan plan) =>
        _literalRefusals.GetValue(plan, FindLiteralRefusals);

    internal static string? LiteralRefusalFor(SemanticExecutionPlan plan, SemanticId artifact, SemanticId readModel)
    {
        var refusals = LiteralRefusals(plan);
        return refusals.GetValueOrDefault(artifact) ??
            refusals.FirstOrDefault(refusal => plan.Projections[refusal.Key].ReadModel == readModel).Value;
    }

    static IEnumerable<SemanticId>? InitialProductions(SemanticExecutionPlan plan, SemanticId artifact)
    {
        if (plan.Commands.TryGetValue(artifact, out var command))
        {
            return command.Produces.Select(produced => produced.EventContract);
        }

        return plan.Reactions.FirstOrDefault(candidate => candidate.Id == artifact) is { } reaction
            ? SemanticRunReactionAdmission.Productions(plan, reaction)
            : null;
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

    static IEnumerable<SemanticId> UnselectedProjections(SemanticExecutionPlan plan) =>
        SemanticPlanAdmission.Compilation(plan).UnselectedIssues.Select(issue => issue.Artifact).Where(plan.Projections.ContainsKey).Distinct();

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
        var excluded = UnselectedProjections(plan).Union(LiteralRefusals(plan).Keys).ToHashSet();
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
