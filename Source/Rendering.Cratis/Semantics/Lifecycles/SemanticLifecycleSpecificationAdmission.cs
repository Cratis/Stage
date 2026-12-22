// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Lifecycles;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Lifecycles;

/// <summary>Separates native lifecycle coverage from examples that still run only through Stage's reference verifier.</summary>
internal static class SemanticLifecycleSpecificationAdmission
{
    internal static ImmutableArray<LifecycleSpecificationCoverage> Classify(SemanticApplicationContext context, bool rendersLifecycles)
    {
        // Lifecycle grains are application-owned. A scoped plan does not select them or their specifications.
        if (context.Request.Scope.Kind != ArtifactRenderScopeKind.Application) return [];

        return
        [
            .. context.Application.StateMachines.SelectMany(machine => Examples(false, machine.Name, machine.Specifications)
                .Select(example => new LifecycleSpecificationCoverage(example.Identity, example.Specification, machine, MachineExclusion(context, machine, example.Specification, rendersLifecycles)))),
            .. context.Application.Workflows.SelectMany(workflow => Examples(true, workflow.Name, workflow.Specifications)
                .Select(example => new LifecycleSpecificationCoverage(example.Identity, example.Specification, null, "Workflow specifications are not generated yet.")))
        ];
    }

    internal static IEnumerable<ArtifactRenderDiagnostic> Warnings(SemanticApplicationContext context, LifecycleSpecificationCoverage example)
    {
        var count = Math.Max(1, example.Specification.Then.Length);
        for (var index = 0; index < count; index++)
        {
            var expectation = example.Specification.Then.IsEmpty ? null : example.Specification.Then[index];
            var identity = example.Identity with { ExpectationOrdinal = expectation is null ? 0 : index + 1 };
            var subject = expectation is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" expectation {identity.ExpectationOrdinal} ({expectation.Kind}{(expectation.Target is { } target ? $" {target}" : string.Empty)})");
            yield return new(
                LifecycleCodes.SpecificationNotRendered,
                ArtifactRenderDiagnosticSeverity.Warning,
                string.Create(CultureInfo.InvariantCulture, $"{(identity.IsWorkflow ? "Workflow" : "State machine")} '{identity.Owner}' example '{identity.Example}' (#{identity.Ordinal}){subject} has no generated specification. {example.Exclusion}"),
                context.Application.Id)
            {
                Source = context.Request.LifecycleExampleOrigins.GetValueOrDefault(identity)
            };
        }
    }

    static IEnumerable<(LifecycleExampleIdentity Identity, SemanticLifecycleSpecification Specification)> Examples(bool isWorkflow, string owner, ImmutableArray<SemanticLifecycleSpecification> examples)
    {
        var ordinals = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var example in examples)
        {
            var ordinal = ordinals.GetValueOrDefault(example.Name) + 1;
            ordinals[example.Name] = ordinal;
            yield return (new(isWorkflow, owner, example.Name, ordinal), example);
        }
    }

    static string? MachineExclusion(SemanticApplicationContext context, SemanticStateMachine machine, SemanticLifecycleSpecification specification, bool rendersLifecycles)
    {
        if (!rendersLifecycles) return "The lifecycle implementation was not admitted for rendering.";
        if (specification.WhenAppended is not { } append || !specification.Outcomes.IsDefaultOrEmpty || specification.WhenStarted is not null)
        {
            return "Native state machine examples append an event and do not declare node outcomes.";
        }

        if (specification.Then.IsDefaultOrEmpty || specification.Then.Any(expectation => expectation.Kind != SemanticLifecycleExpectationKind.State))
        {
            return "Native state machine examples currently assert only the resulting state, not entering effects.";
        }

        if (specification.Then.Any(expectation => !machine.States.Any(state => string.Equals(state.Name, expectation.Target, StringComparison.Ordinal))))
        {
            return "The expected state has no generated state type.";
        }

        var facts = specification.Given.Add(append);
        if (facts.Any(fact => !HasExactPayload(context, fact)))
        {
            return "The fixture payload does not match its event contract.";
        }

        if (facts.Any(fact => fact.EventSource is null || fact.Route is not null || fact.Unrouted || fact.ExpectedTags is not null))
        {
            return "Native state machine examples require explicit event sources and the default event route.";
        }

        if (append.EventSource?.Value is SemanticTextValue { Value.Length: 0 })
        {
            return "The append must identify a non-empty state machine grain key.";
        }

        var delivered = facts.Select(fact => fact.EventContract).ToHashSet();
        var targets = machine.Transitions.Where(transition => delivered.Contains(transition.Event)).Select(transition => transition.To).ToHashSet(StringComparer.Ordinal);
        targets.Add(machine.States.Single(state => state.IsInitial).Name);

        // The first delivered event activates the machine in the state the read model names, which can be any of them.
        if (SemanticLifecycleStateResolution.Member(machine, context.ReadModels[machine.ReadModel]) is not null)
        {
            targets.UnionWith(machine.States.Select(state => state.Name));
        }

        if (machine.States.Any(state => targets.Contains(state.Name) && !state.Entering.IsDefaultOrEmpty) || StartsWorkflow(context, machine, targets))
        {
            return "Replaying the fixture can enter a state with side effects.";
        }

        if (context.Request.ExecutionPlan.Captures.Values.Any(capture => capture.EventsSource is { KeyIsEventSource: true } source && source.Events.Any(delivered.Contains)))
        {
            return "These facts use a capture-defined event source key.";
        }

        var projections = context.Projections.Values.Count(projection => projection.ReadModel == machine.ReadModel && projection.Target == SemanticProjectionTargetKind.ReadModel);
        return projections == 1 ? null : "The followed read model needs one generated projection for native replay.";
    }

    static bool HasExactPayload(SemanticApplicationContext context, SemanticSpecificationEvent fact) =>
        context.Events.TryGetValue(fact.EventContract, out var contract) && fact.Values.Length == contract.Properties.Length &&
        contract.Properties.Select(property => property.Id).ToHashSet().SetEquals(fact.Values.Select(value => value.TargetProperty));

    static bool StartsWorkflow(SemanticApplicationContext context, SemanticStateMachine machine, HashSet<string> states) =>
        context.Application.Workflows.SelectMany(workflow => workflow.Nodes).Any(node =>
            node is { Kind: SemanticWorkflowNodeKind.Trigger, TriggerKind: SemanticWorkflowTriggerKind.StateEntered } &&
            string.Equals(node.StateMachine, machine.Name, StringComparison.Ordinal) && node.State is { } state && states.Contains(state));
}

internal sealed record LifecycleSpecificationCoverage(
    LifecycleExampleIdentity Identity,
    SemanticLifecycleSpecification Specification,
    SemanticStateMachine? Machine,
    string? Exclusion);
