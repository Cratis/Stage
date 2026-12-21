// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

internal static partial class SemanticSpecificationAdmission
{
    /// <summary>
    /// Gets whether the selected trigger invokes exactly one command that a slice other than the specification's declares.
    /// </summary>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="specification">The specification.</param>
    /// <param name="selected">The selected reaction trigger.</param>
    /// <returns>Whether the invoked command is decided only, keeping none of its facts.</returns>
    internal static bool InvokesForeignCommand(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected) =>
        selected.Trigger.Invokes.Length == 1 && !context.DeclaringSlice(specification.Id).Declares(selected.Trigger.Invokes[0].Command);

    internal static SemanticReactionSpecification SelectReaction(SemanticApplicationContext context, SemanticSpecification specification)
    {
        var candidates = ReactionCandidates(context, specification).ToArray();

        return specification.ThenNoEvents || specification.WhenRedelivered is not null ? candidates.Single() : candidates.Single(candidate => candidate.Fires);
    }

    /// <summary>
    /// Gets whether a reaction specification runs its invoked commands for real so their refusal branches settle.
    /// </summary>
    /// <param name="specification">The specification.</param>
    /// <param name="selected">The selected reaction trigger.</param>
    /// <returns>Whether the refusal harness renders it; invocation expectations alone check the recorded command's result.</returns>
    internal static bool UsesRefusalScenario(SemanticSpecification specification, SemanticReactionSpecification selected) =>
        selected.Trigger.Invokes.Any(invocation => !invocation.OnRefused.IsDefaultOrEmpty) && (specification.ThenInvocations.IsDefaultOrEmpty || HasRefusalOutcome(specification));

    static IEnumerable<SemanticReactionSpecification> ReactionCandidates(SemanticApplicationContext context, SemanticSpecification specification) =>
        SemanticReactionSpecification.Candidates(context, specification, SemanticReactionSpecification.Input(specification))
            .Where(candidate => specification.WhenRedelivered is not { } redelivery || candidate.Reaction.Id == redelivery.Reaction);

    static void ValidateReactionAppend(SemanticApplicationContext context, SemanticSpecification specification, ICollection<ArtifactRenderDiagnostic> diagnostics)
    {
        if ((NativeReactionBodyRejection(context, specification) ?? ReactionAppendRejection(context, specification, diagnostics)) is not { } reason) return;
        diagnostics.Add(new("STAGE-ESM-011", ArtifactRenderDiagnosticSeverity.Error, $"Specification '{specification.Name}' cannot render: {reason}", specification.Id));
    }

    static string? NativeReactionBodyRejection(SemanticApplicationContext context, SemanticSpecification specification)
    {
        var inputs = specification.GivenEvents.Select(given => new SemanticSpecificationAppend(given.EventContract, given.Values)
        {
            EventSource = given.EventSource,
            Route = given.Route
        }).Append(SemanticReactionSpecification.Input(specification));
        var selected = inputs.SelectMany(input => SemanticReactionSpecification.Candidates(context, specification, input))
            .FirstOrDefault(candidate => candidate.Trigger.RequirementId is not null);
        if (selected is null) return null;
        string? reason;
        if (specification.GivenEvents.Any(given => SemanticReactionSpecification.Candidates(context, specification, new(given.EventContract, given.Values)).Any(candidate => candidate.Trigger.RequirementId is not null)))
            reason = "Native reaction bodies in given history are not supported.";
        else if (SemanticReactionSpecification.Input(specification).EventSource is null)
            reason = "An explicit triggering event source is required.";
        else
            reason = SemanticReactionBodySpecification.Rejection(context, specification, selected);
        return reason is null ? null : $"Stage cannot execute native reaction bodies in generated specs (reaction '{selected.Reaction.Name}'). {reason}";
    }

    static string? ReactionAppendRejection(SemanticApplicationContext context, SemanticSpecification specification, ICollection<ArtifactRenderDiagnostic> diagnostics)
    {
        if (ReactionFixtureRejection(context, specification) is { } reason) return reason;
        var append = SemanticReactionSpecification.Input(specification);
        var candidates = ReactionCandidates(context, specification);
        var active = (specification.ThenNoEvents || specification.WhenRedelivered is not null ? candidates : candidates.Where(candidate => candidate.Fires)).ToArray();
        if (active.Length != 1)
        {
            if (specification.WhenRedelivered is not null)
                return "A redelivery must select exactly one event trigger on its named reaction; fan-out requires a settlement harness.";

            return specification.ThenNoEvents
                ? "A no-events append must have exactly one observer trigger; fan-out and no-observer appends require an event-log delta and settlement harness."
                : "The append must select one reaction trigger, not fan-out or a non-reaction append.";
        }

        if (ConstraintTargetAppendRejection(context, specification, active[0]) is { } constraintReason) return constraintReason;

        if (UsesRefusalScenario(specification, active[0]))
            return RefusalSettlementRejection(context, specification, active[0]);

        // Invocation expectations alone check the command's result without running refusal branch effects.
        if (InvocationRefusalIdentityRejection(context, specification, active[0]) is { } refusalReason) return refusalReason;

        // An invocation inside a no-events append, or one whose facts set off further reactions, runs for real until the cascade settles.
        if (UsesSettlementScenario(context, specification, active[0]))
            return SettlementScenarioRejection(context, specification, active[0]);

        // Screenplay decision 0115: a command another slice owns is decided for its outcome, but its facts are not the specification's.
        var foreign = InvokesForeignCommand(context, specification, active[0]);
        if (foreign && !specification.ThenEvents.IsEmpty)
        {
            return "A specification keeps only its own slice's facts; the invoked command belongs to another slice, so its events cannot be stated (Screenplay decision 0115).";
        }

        if (specification.ThenNoEvents && !active[0].Trigger.Invokes.IsEmpty && !foreign)
        {
            return "No-events append specifications support production-only reactions; invoked commands require a settlement harness.";
        }

        var selected = active[0];
        if (UsesReactionContext(selected.Reaction, append.EventContract))
            return "Reaction specifications cannot supply deterministic $context values.";

        return ReactionEffectRejection(context, specification, selected) ?? ReactionOutcomeRejection(context, specification, selected, diagnostics);
    }

    static string? ReactionFixtureRejection(SemanticApplicationContext context, SemanticSpecification specification)
    {
        var append = SemanticReactionSpecification.Input(specification);
        if (specification.WhenRedelivered is not null && specification.GivenEvents.Any(given =>
            !HasRenderableReactionSource(context, given.EventSource) ||
            (given.Route is not null && !SemanticSpecificationRouteRendering.CanFormat(given.Route, context))))
        {
            return "Redelivery history requires losslessly representable event sources and portable stream identities.";
        }

        if (HasReactionReadExpectations(specification))
            return "Reaction append scenarios do not materialize read-model, query or absence expectations.";
        if (!HasRenderableReactionFixtures(context, specification))
            return "The append or given events cannot be represented faithfully by a reactor scenario.";
        if (!HasRenderableReactionSource(context, append.EventSource))
            return "The appended event source must be losslessly representable.";
        if (!HasRenderableReactionRoute(context, append))
            return "The append route's stream identity cannot be formatted portably.";

        return null;
    }

    static string? RefusalSettlementRejection(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected) =>
        specification.WhenRedelivered is not null
            ? "Redelivery with invocation refusal branches requires a context-preserving refusal settlement harness."
            : RefusalScenarioRejection(context, specification, selected);

    static string? RefusalScenarioRejection(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected)
    {
        if (specification.ThenErrors.Length > 1 || !HasRenderableErrors(context, specification, null))
        {
            return "Refusal scenarios cannot faithfully assert coded, multiple or localized rejection expectations; only one uncoded portable error message is supported.";
        }

        var trigger = selected.Trigger;
        if (!trigger.Produces.IsEmpty)
        {
            return "Refusal scenarios do not support mixed direct productions and invocations.";
        }

        if (specification.WhenAppended!.EventSource is null || specification.WhenAppended.Route is not null || specification.GivenEvents.Any(given => given.Route is not null))
        {
            return "Refusal scenarios require an explicit append source and unrouted fixtures.";
        }

        if (UsesReactionContext(selected.Reaction, trigger.Source))
        {
            return "Refusal scenarios cannot supply deterministic $context values.";
        }

        var commands = trigger.Invokes.Where(invocation => invocation.Ability is null).Select(invocation => context.Commands[invocation.Command]).ToArray();
        if (commands.Select(command => SemanticOpaqueBodyDependencies.InvocationRejection(context, command)).FirstOrDefault(reason => reason is not null) is { } operationReason)
        {
            return $"Refusal scenarios cannot settle invoked rules that read the operation context: {operationReason}.";
        }

        if (commands.Any(command => command.Properties.Any(property => !IsRefusalScalarType(property.Type))))
        {
            return "Refusal scenarios require scalar commands.";
        }

        if (commands.Length > 1 && commands.Any(command => !command.Reads.IsDefaultOrEmpty || command.Properties.Any(property => property.IsGenerated)))
        {
            return "Refusal scenarios run exactly one invoked command when it is protected or has generated properties.";
        }

        // A generated property is a fixture the specification pins ('given generated <Command>.<property> = <value>'); a draw would make every id the scenario names unknowable.
        if (commands.SelectMany(command => command.Properties.Where(property => property.IsGenerated).Select(property => (command, property)))
            .Any(generated => !specification.GivenGenerated.Any(pinned => pinned.Command == generated.command.Id && pinned.Property == generated.property.Id)))
        {
            return "Refusal scenarios require every generated property of the invoked command to be pinned with 'given generated <Command>.<property>'.";
        }

        // The commands the reaction invokes run through the real command pipeline, which enforces the constraints their events are targets of.
        // What a refusal branch appends does not: the reactor executor appends it straight to the log.
        var products = SemanticReactionProductions.For(trigger).Concat(commands.SelectMany(command => SemanticCommandEventEntries.For(command))).ToArray();
        if (SemanticReactionProductions.For(trigger).Any(produced => IsReactionConstraintTarget(context, produced.EventContract)))
        {
            return "Refusal scenarios do not yet reproduce constraint-target branch outputs.";
        }

        // A command another slice owns is decided without its facts being kept, so its events set off nothing (Screenplay decision 0115).
        var kept = SemanticReactionProductions.For(trigger)
            .Concat(commands.Where(command => AdoptsInvocation(context, specification, command.Id)).SelectMany(command => SemanticCommandEventEntries.For(command)));
        if (EventReactionTriggers(context, specification).Any(next => kept.Any(produced => produced.EventContract == next.Source)))
        {
            return "Generated refusal scenarios do not settle deeper reaction cascades.";
        }

        if (specification.ThenEventsInAnyOrder || specification.ThenReturns is not null ||
            specification.ThenEvents.Any(expected => !HasRenderableProductionExpectation(context, expected)) ||
            products.Any(produced => context.Events[produced.EventContract].Properties.Any(property => !IsRefusalScalarType(property.Type))))
        {
            return "Refusal scenarios require ordered scalar event expectations without a response.";
        }

        return null;
    }

    static bool IsRefusalScalarType(SemanticTypeReference type) =>
        !type.IsCollection && !type.IsOptional && type.Kind is SemanticTypeReferenceKind.Primitive or SemanticTypeReferenceKind.Concept;

    static bool HasReactionReadExpectations(SemanticSpecification specification) =>
        !specification.GivenReadModels.IsEmpty || !specification.ThenReadModels.IsEmpty || !specification.ThenQueries.IsEmpty || !specification.ThenAbsentReadModels.IsEmpty;

    static bool HasRenderableReactionFixtures(SemanticApplicationContext context, SemanticSpecification specification) =>
        HasRenderableGivenEvents(context, specification) && EventMatches(context, new(SemanticReactionSpecification.Input(specification).EventContract, SemanticReactionSpecification.Input(specification).Values));

    static bool HasRenderableReactionSource(SemanticApplicationContext context, SemanticEventSourceIdentity? source) =>
        source is null || (IsScalar(source.Value) && IsLosslessEventSource(context, source.Type));

    static bool HasRenderableReactionRoute(SemanticApplicationContext context, SemanticSpecificationAppend append) =>
        append.Route is null || SemanticSpecificationRouteRendering.CanFormat(append.Route, context);

    static string? ReactionEffectRejection(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected)
    {
        var trigger = selected.Trigger;
        if (HasUnsupportedReactionEffects(trigger))
            return "Only production-only reactions or one invoked command are supported.";
        if (trigger.Produces.Any(produced => IsReactionConstraintTarget(context, produced.EventContract)))
            return "A produced event is an append-time constraint target; the scenario only records reactor effects.";
        if (LosesReactionDestination(specification, trigger))
            return "A sourceless append cannot preserve a production that omits 'for'.";
        if (HasDeeperReactionCascade(context, specification, selected))
            return "Generated reactor scenarios do not settle deeper reaction cascades.";

        // Protected invocation-only specs assert settlement, including the constraint identity when the command is refused.
        return SemanticInvocationRefusalAssertion.ProtectedInvocation(specification, trigger) is null &&
            selected.InvokedProductions(specification, context).Any(produced => IsReactionConstraintTarget(context, produced.EventContract))
            ? "An invoked command produces an append-time constraint target." : null;
    }

    static string? InvocationRefusalIdentityRejection(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected)
    {
        if (SemanticInvocationRefusalAssertion.ProtectedInvocation(specification, selected.Trigger) is not { } invocation) return null;
        if (invocation.OnRefused.FirstOrDefault(branch => !SemanticInvocationRefusalAssertion.CanMatch(branch)) is { } unsupported)
            return $"Cannot match refusal selector '{unsupported.Selector}' against the invoked command result.";
        return UsesRecordingAppendScenario(context, specification, selected)
            ? "The constraint-target append scenario only records the invocation and cannot assert the invoked command's refusal." : null;
    }

    static bool HasUnsupportedReactionEffects(SemanticReactionTrigger trigger) =>
        trigger.Invokes.Length > 1 || (!trigger.Invokes.IsEmpty && !trigger.Produces.IsEmpty);

    static bool LosesReactionDestination(SemanticSpecification specification, SemanticReactionTrigger trigger) =>
        SemanticReactionSpecification.Input(specification).EventSource is null && trigger.Produces.Any(produced => produced.Destination is null);

    static bool HasDeeperReactionCascade(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected)
    {
        // A command another slice owns is decided without its facts being kept, so its events set off nothing (Screenplay decision 0115).
        var products = selected.Trigger.Produces.Select(produced => produced.EventContract).ToHashSet();
        if (!InvokesForeignCommand(context, specification, selected))
        {
            products.UnionWith(selected.InvokedProductions(specification, context).Select(produced => produced.EventContract));
        }

        return EventReactionTriggers(context, specification).Any(next => products.Contains(next.Source));
    }

    static string? ReactionOutcomeRejection(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected, ICollection<ArtifactRenderDiagnostic> diagnostics)
    {
        if (selected.Trigger.Invokes.IsEmpty)
            return ProductionExpectationsMatch(context, specification, selected) ? null : "The production expectations cannot be represented by this reactor scenario.";

        // The authored caller belongs to the append specification, not the invoked command.
        var lowered = selected.Lower(specification, context) with { GivenCaller = null };

        // The original append has no command action. Apply the command generation safeguard only after lowering.
        if (!WithRenderableGeneratedValues(context, [lowered], diagnostics).Any()) return null;

        var foreignInvocationExpectations = AssertsForeignInvocation(context, specification, selected);
        return CanRenderSpecification(context, lowered, reactionInvocation: true, foreignInvocationExpectations: foreignInvocationExpectations) ? null : RejectionReason(context, lowered);
    }

    static bool UsesReactionContext(SemanticReaction reaction, SemanticId source) => reaction.Triggers.Any(trigger => trigger.Source == source &&
        (SemanticReactionProductions.For(trigger).Any(produced => produced.Destination is SemanticEventContextExpression || produced.Mappings.Any(mapping => mapping.Source is SemanticEventContextExpression)) ||
        trigger.Invokes.Any(invocation => invocation.Mappings.Any(mapping => mapping.Source is SemanticEventContextExpression))));

    static bool ProductionExpectationsMatch(SemanticApplicationContext context, SemanticSpecification specification, SemanticReactionSpecification selected) =>
        HasOnlyProductionOutcomes(specification) && (selected.Trigger.RequirementId is not null || specification.ThenNoEvents || specification.ThenEvents.Length == selected.Trigger.Produces.Length) &&
        specification.ThenEvents.All(expected => HasRenderableProductionExpectation(context, expected)) &&
        (selected.Trigger.RequirementId is not null || specification.ThenNoEvents || ProductionContractsMatch(specification, selected.Trigger));

    static bool HasOnlyProductionOutcomes(SemanticSpecification specification) =>
        !specification.ThenDenied && specification.ThenErrors.IsEmpty && specification.ThenReturns is null;

    static bool HasRenderableProductionExpectation(SemanticApplicationContext context, SemanticSpecificationEvent expected) =>
        EventMatches(context, expected) && expected.Route is null && HasRenderableReactionSource(context, expected.EventSource);

    static bool ProductionContractsMatch(SemanticSpecification specification, SemanticReactionTrigger trigger) => specification.ThenEventsInAnyOrder
        ? specification.ThenEvents.GroupBy(expected => expected.EventContract).All(group => trigger.Produces.Count(produced => produced.EventContract == group.Key) == group.Count())
        : specification.ThenEvents.Select(expected => expected.EventContract).SequenceEqual(trigger.Produces.Select(produced => produced.EventContract));
}
