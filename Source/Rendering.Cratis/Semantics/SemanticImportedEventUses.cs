// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics.Projections;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Identifies uses that need more than a CLR event type, a converted value, or a specification fixture.</summary>
internal static class SemanticImportedEventUses
{
    internal static IEnumerable<ArtifactRenderDiagnostic> Refused(
        SemanticApplicationContext context,
        IReadOnlyList<LocatedSemanticSlice> slices,
        IReadOnlyDictionary<SemanticId, OriginContractEvent> imports)
    {
        if (imports.Count == 0)
        {
            return [];
        }

        var uses = slices.SelectMany(located => InSlice(located.Slice));
        var constraints = SemanticCratisAdmission.SelectedConstraints(context, slices).Select(selected => selected.Constraint);
        uses = uses.Concat(constraints.SelectMany(constraint => constraint.Targets.Select(target => target.EventContract)
            .Concat(constraint.ReleasedBy).Select(id => (id, $"constraint '{constraint.Name}'"))));
        if (context.Request.Scope.Kind == ArtifactRenderScopeKind.Application)
        {
            uses = uses.Concat(ApplicationUses(context.Application));
        }

        return uses.Distinct().Where(use => imports.ContainsKey(use.Event)).Select(use =>
            SemanticOriginContracts.Error(use.Event, $"Imported event '{context.Events[use.Event].Name}' cannot be used in {use.Construct}."));
    }

    internal static IEnumerable<(SemanticId Event, string Construct)> BodyUses(SemanticSlice slice) =>
        ReducerUses(slice).Concat((slice.Reactions.IsDefault ? [] : slice.Reactions).SelectMany(ReactionUses));

    internal static IEnumerable<(SemanticId Event, string Construct)> ApplicationUses(SemanticApplication application) =>
        (application.GraphProjections.IsDefault ? [] : application.GraphProjections).SelectMany(projection => projection.Nodes.Concat(projection.Edges)
            .SelectMany(element => element.Handlers).Select(handler => (handler.Event, $"graph projection '{projection.Name}'")))
        .Concat(application.Workflows.SelectMany(workflow => workflow.Nodes
            .Where(node => node is { Kind: SemanticWorkflowNodeKind.Trigger, TriggerKind: SemanticWorkflowTriggerKind.Event } or { Kind: SemanticWorkflowNodeKind.Wait, Duration: null })
            .Select(node => (node.Event, $"{(node.Kind == SemanticWorkflowNodeKind.Wait ? "wait" : "trigger")} in workflow '{workflow.Name}'"))))
        .Concat((application.StateMachines.IsDefault ? [] : application.StateMachines).SelectMany(machine => machine.Transitions
            .Select(transition => (transition.Event, $"transition in state machine '{machine.Name}'"))));

    static IEnumerable<(SemanticId Event, string Construct)> InSlice(SemanticSlice slice) =>
        slice.Projections.SelectMany(projection =>
                ProjectionReferencedEventNamesAreUnique.Contracts(projection)
                    .Concat(projection.Target == SemanticProjectionTargetKind.Event ? [projection.ReadModel] : [])
                    .Select(id => (id, $"projection '{projection.Name}'")))
            .Concat(ReducerUses(slice))
            .Concat(slice.Commands.SelectMany(command => SemanticCommandEventEntries.For(command)
                .Select(produced => (produced.EventContract, $"production by command '{command.Name}'"))))
            .Concat(slice.Captures.SelectMany(capture => capture.Appends
                .Concat((capture.Children.IsDefault ? [] : capture.Children).SelectMany(child => child.Appends))
                .Concat((capture.Nested.IsDefault ? [] : capture.Nested).SelectMany(nested => nested.Appends))
                .Select(append => (append.EventContract, $"append by capture '{capture.Name}'"))))
            .Concat((slice.Reactions.IsDefault ? [] : slice.Reactions).SelectMany(ReactionUses));

    static IEnumerable<(SemanticId Event, string Construct)> ReducerUses(SemanticSlice slice) =>
        slice.Reducers.SelectMany(reducer => reducer.Transitions.Select(transition => transition.EventContract)
            .Concat(reducer.Target == SemanticProjectionTargetKind.Event ? [reducer.ReadModel] : [])
            .Select(id => (id, $"reducer '{reducer.Name}'")));

    static IEnumerable<(SemanticId Event, string Construct)> ReactionUses(SemanticReaction reaction) =>
        reaction.Triggers.Where(trigger => trigger.Kind == SemanticReactionTriggerKind.Event)
            .Select(trigger => (trigger.Source, $"trigger of reaction '{reaction.Name}'"))
            .Concat(reaction.Triggers.SelectMany(SemanticReactionProductions.For)
                .Select(produced => (produced.EventContract, $"production by reaction '{reaction.Name}'")));
}
