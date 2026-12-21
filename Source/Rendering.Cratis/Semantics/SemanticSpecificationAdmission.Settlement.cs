// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Admits reaction specifications the settlement harness runs: the invoked command executes for real, and the reactions its facts set off are driven until the run settles.
/// </summary>
internal static partial class SemanticSpecificationAdmission
{
    /// <summary>
    /// Gets whether a reaction specification needs settlement: its invoked command must run inside a no-events append, or its facts set off further reactions.
    /// </summary>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="specification">The specification.</param>
    /// <param name="selected">The selected reaction trigger.</param>
    /// <returns>Whether the settlement harness renders it.</returns>
    internal static bool UsesSettlementScenario(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected) =>
        !UsesRefusalScenario(specification, selected) && !UsesRecordingAppendScenario(context, specification, selected) &&
        selected.Trigger.Produces.IsEmpty && selected.Trigger.Invokes is [{ Ability: null } invocation] && invocation.OnRefused.IsDefaultOrEmpty &&
        !InvokesForeignCommand(context, specification, selected) &&
        (specification.ThenNoEvents || HasDeeperReactionCascade(context, specification, selected));

    /// <summary>
    /// Gets the reactions the facts of a settled invocation can set off, in the order the reference executor delivers to them.
    /// </summary>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="specification">The specification.</param>
    /// <param name="selected">The selected reaction trigger.</param>
    /// <returns>Each reachable reaction with the event contracts it is delivered.</returns>
    internal static IReadOnlyList<(SemanticReaction Reaction, IReadOnlyList<SemanticId> Sources)> SettlementCascade(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected)
    {
        var reachable = ReachableContracts(context, specification, selected);
        return [.. RunningReactions(context, specification).OrderBy(reaction => reaction.Id.ToString(), StringComparer.Ordinal)
            .Select(reaction => (reaction, (IReadOnlyList<SemanticId>)[.. CascadeTriggers(reaction, reachable).Select(trigger => trigger.Source).Distinct()]))
            .Where(entry => entry.Item2.Count > 0)];
    }

    static string? SettlementScenarioRejection(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected)
    {
        var command = context.Commands[selected.Trigger.Invokes[0].Command];
        if (!HasOnlyProductionOutcomes(specification) || specification.ThenEventsInAnyOrder ||
            specification.ThenEvents.Any(expected => !HasRenderableProductionExpectation(context, expected)))
        {
            return "Settlement scenarios require ordered event expectations without errors, denial or a response.";
        }

        if (SettlementFixtureRejection(context, specification, selected, command) is { } fixtureReason) return fixtureReason;
        if (SemanticOpaqueBodyDependencies.InvocationRejection(context, command) is { } operationReason)
            return $"Settlement scenarios cannot settle invoked rules that read the operation context: {operationReason}.";
        if (command.Properties.Any(property => !IsRefusalScalarType(property.Type)))
            return "Settlement scenarios require scalar commands.";

        // A generated property is a fixture the specification pins ('given generated <Command>.<property> = <value>'); a draw would make every id the scenario names unknowable.
        if (command.Properties.Any(property => property.IsGenerated && !specification.GivenGenerated.Any(pinned => pinned.Command == command.Id && pinned.Property == property.Id)))
            return "Settlement scenarios require every generated property of the invoked command to be pinned with 'given generated <Command>.<property>'.";

        return CascadeRejection(context, specification, selected, command);
    }

    static string? SettlementFixtureRejection(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected, SemanticCommand command)
    {
        if (specification.GivenEvents.Any(given => given.Route is not null) || specification.WhenAppended?.Route is not null ||
            (specification.WhenAppended is not null && specification.WhenAppended.EventSource is null))
        {
            return "Settlement scenarios require an explicit append source and unrouted fixtures.";
        }

        // A redelivered occurrence is read back from the seeded log, which decision reads do not seed.
        if (specification.WhenRedelivered is not null && !command.Reads.IsDefaultOrEmpty)
            return "Settlement scenarios cannot redeliver to a reaction whose invoked command reads decisions.";

        return UsesReactionContext(selected.Reaction, selected.Trigger.Source) ? "Settlement scenarios cannot supply deterministic $context values." : null;
    }

    static string? CascadeRejection(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected, SemanticCommand command)
    {
        var reachable = ReachableContracts(context, specification, selected);
        var triggers = RunningReactions(context, specification).SelectMany(reaction => CascadeTriggers(reaction, reachable).Select(trigger => (reaction, trigger))).ToArray();
        if (triggers.Any(entry => !entry.trigger.Invokes.IsEmpty || entry.trigger.RequirementId is not null || entry.reaction.From is not null))
            return "Generated settlement scenarios cascade only into production-only reactions without native bodies or observer filters.";
        if (triggers.Any(entry => UsesReactionContext(entry.reaction, entry.trigger.Source)))
            return "Generated settlement scenarios cannot supply deterministic $context values to cascading reactions.";
        if (triggers.Any(entry => entry.trigger.Produces.Any(produced => IsReactionConstraintTarget(context, produced.EventContract))))
            return "Generated settlement scenarios do not reproduce constraint targets a cascading reaction appends.";

        // Every hop of an acyclic cascade appends a bounded batch, so it settles; a cycle may never settle.
        if (IsCyclic(triggers.Select(entry => entry.trigger)))
            return "The reaction cascade feeds back into itself, so a generated settlement scenario cannot prove that it settles.";

        var products = command.Produces.Select(produced => produced.EventContract).Concat(triggers.SelectMany(entry => entry.trigger.Produces).Select(produced => produced.EventContract));
        return products.Any(contract => context.Events[contract].Properties.Any(property => !IsRefusalScalarType(property.Type)))
            ? "Settlement scenarios require scalar events." : null;
    }

    static HashSet<SemanticId> ReachableContracts(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected)
    {
        var running = RunningReactions(context, specification).ToArray();
        var pending = new Queue<SemanticId>(context.Commands[selected.Trigger.Invokes[0].Command].Produces.Select(produced => produced.EventContract));
        var reached = new HashSet<SemanticId>();
        while (pending.TryDequeue(out var contract))
        {
            if (!reached.Add(contract)) continue;
            foreach (var produced in running.SelectMany(reaction => CascadeTriggers(reaction, [contract])).SelectMany(trigger => trigger.Produces))
            {
                pending.Enqueue(produced.EventContract);
            }
        }

        return reached;
    }

    static IEnumerable<SemanticReactionTrigger> CascadeTriggers(SemanticReaction reaction, HashSet<SemanticId> reachable) =>
        reaction.Triggers.Where(trigger => trigger.Kind == SemanticReactionTriggerKind.Event && reachable.Contains(trigger.Source));

    static bool IsCyclic(IEnumerable<SemanticReactionTrigger> triggers)
    {
        var edges = triggers.SelectMany(trigger => trigger.Produces.Select(produced => (From: trigger.Source, To: produced.EventContract)))
            .ToLookup(edge => edge.From, edge => edge.To);
        var visiting = new HashSet<SemanticId>();
        var done = new HashSet<SemanticId>();

        bool Visit(SemanticId contract)
        {
            if (done.Contains(contract)) return false;
            if (!visiting.Add(contract)) return true;
            var cyclic = edges[contract].Any(Visit);
            visiting.Remove(contract);
            done.Add(contract);
            return cyclic;
        }

        return edges.Select(group => group.Key).Any(Visit);
    }
}
