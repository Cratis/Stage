// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Admits the supported state-change shape.
/// </summary>
internal static partial class SemanticCratisAdmission
{
    const string UnallocatedDestination = "STAGE-ESM-053";

    /// <summary>Gets the STAGE-ESM-006 production refusals of a command that are about its shape rather than its event routing.</summary>
    /// <param name="context">The indexed application.</param>
    /// <param name="command">The command.</param>
    /// <returns>The shape refusals, as admission emits them when it refuses the command.</returns>
    internal static IEnumerable<ArtifactRenderDiagnostic> ProductionShapeRefusals(SemanticApplicationContext context, SemanticCommand command)
    {
        if (command.Produces.Any(produced => HasUnsupportedArithmetic(produced, command, context))) yield return UnsupportedArithmetic(command);
        foreach (var refusal in UnrenderableConditions(context, command)) yield return refusal;
        SemanticProducedEvent[] unrenderable = [.. UnrenderableProductions(context, command)];
        if (unrenderable.Length > 0 && unrenderable.All(produced => HasRenderableRouting(produced, command, context))) yield return UnrenderableProduction(command);
    }

    static void ValidateStateChange(
        SemanticApplicationContext context,
        SemanticSlice slice,
        List<ArtifactRenderDiagnostic> diagnostics)
    {
        if (slice.Commands.IsEmpty)
        {
            diagnostics.Add(Error("STAGE-ESM-004", $"State-change slice '{slice.Name}' must contain at least one command.", slice.Id));
            return;
        }

        foreach (var command in slice.Commands)
        {
            ValidateCommand(context, slice, command, diagnostics);
        }
    }

    static void ValidateCommand(
        SemanticApplicationContext context,
        SemanticSlice slice,
        SemanticCommand command,
        List<ArtifactRenderDiagnostic> diagnostics)
    {
        if (!GeneratedPascalCase.CommandMembersAreUnique(command.Name, command.Properties.Select(property => property.Name)))
        {
            var duplicates = command.Properties.GroupBy(property => Identifiers.ToPascalCase(property.Name), StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1).SelectMany(group => group.Select(property => property.Name)).ToArray();
            var declaration = duplicates.Length == 0
                ? $"type name '{command.Name}'"
                : $"properties [{string.Join(", ", duplicates.Select(name => $"'{command.Name}.{name}'"))}]";
            var collision = duplicates.Length == 0 ? "collides with a generated member" : "collide with each other";
            diagnostics.Add(Error("STAGE-ESM-012", $"Command '{command.Name}' cannot render in generated C#: {declaration} {collision}.", command.Id));
            return;
        }

        foreach (var property in command.Properties.Where(property => !property.IsGenerated && context.MemberNames.Property(property) != Identifiers.ToPascalCase(property.Name)))
        {
            diagnostics.Add(new(
                "STAGE-ESM-050",
                ArtifactRenderDiagnosticSeverity.Information,
                $"Command '{command.Name}' property '{property.Name}' is emitted as '{context.MemberNames.Property(property)}' (including its wire and proxy field).",
                command.Id));
        }

        if (command.Response is SemanticRecordCommandResponse && context.ResponseType(command) != $"{Identifiers.ToPascalCase(command.Name)}Response")
        {
            diagnostics.Add(new(
                "STAGE-ESM-050",
                ArtifactRenderDiagnosticSeverity.Information,
                $"Command '{command.Name}' response record is emitted as '{context.ResponseType(command)}' (including its proxy type); its fields keep their names.",
                command.Id));
        }

        if (!ValidateCommandAuthorization(context, command, diagnostics))
        {
            return;
        }

        if (!ValidateCommandCapabilities(context, slice, command, diagnostics))
        {
            return;
        }

        if (SemanticCommandEventEntries.IsResultV2(command))
        {
            var previous = diagnostics.Count;
            ValidateCommandProductions(context, command, diagnostics);
            if (diagnostics.Count == previous && SemanticCommandBodyAdmission.Verify(command, context, diagnostics) is { } pending)
            {
                SemanticCommandBodyAdmission.WarnOnMissingBody(command, pending, context, diagnostics);
            }
            return;
        }

        var pendingHandler = SemanticCommandBodyAdmission.Verify(command, context, diagnostics);

        if (CommandResultError(context, command) is { } resultError)
        {
            diagnostics.Add(resultError);
            return;
        }

        var beforeProductions = diagnostics.Count;
        ValidateCommandProductions(context, command, diagnostics);
        if (pendingHandler is not null && diagnostics.Count == beforeProductions)
        {
            SemanticCommandBodyAdmission.WarnOnMissingBody(command, pendingHandler, context, diagnostics);
        }
    }

    static void ValidateCommandProductions(SemanticApplicationContext context, SemanticCommand command, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var entries = SemanticCommandEventEntries.For(command);
        foreach (var produced in entries.Where(produced => HasUnallocatedDestination(context, command, produced)))
        {
            var eventName = context.Events.TryGetValue(produced.EventContract, out var @event) ? @event.Name : produced.EventContract.ToString();
            diagnostics.Add(Error(UnallocatedDestination, $"Produced event '{eventName}' of command '{command.Name}' has no destination: the model names no event source, and Stage does not yet render event-source identity allocation (Stage#629).", command.Id));
        }

        foreach (var produced in command.Produces.Where(produced => HasUnsupportedArithmetic(produced, command, context)))
        {
            diagnostics.Add(UnsupportedArithmetic(command));
        }

        diagnostics.AddRange(UnrenderableConditions(context, command));

        if (UnrenderableProductions(context, command).Any())
        {
            diagnostics.Add(UnrenderableProduction(command));
        }
    }

    static bool HasUnsupportedArithmetic(SemanticProducedEvent produced, SemanticCommand command, SemanticApplicationContext context) =>
        SemanticConditionArithmetic.Uses(produced.When) && !HasRenderableProductionCondition(produced, command, context);

    static IEnumerable<SemanticProducedEvent> UnrenderableProductions(SemanticApplicationContext context, SemanticCommand command) =>
        SemanticCommandEventEntries.For(command).Where(produced => !HasUnallocatedDestination(context, command, produced) && !HasRenderableProductionShape(produced, command, context) &&
            !IsRefusedForConditionOnly(produced, command, context) &&
            (!SemanticConditionArithmetic.Uses(produced.When) || HasRenderableProductionCondition(produced, command, context)));

    static IEnumerable<ArtifactRenderDiagnostic> UnrenderableConditions(SemanticApplicationContext context, SemanticCommand command) =>
        SemanticCommandEventEntries.For(command)
            .Where(produced => !HasUnallocatedDestination(context, command, produced) && IsRefusedForConditionOnly(produced, command, context))
            .Select(produced => UnrenderableCondition(produced, command, context))
            .Distinct();

    // Everything but the portable condition renders, so the refusal can name the condition instead of the destination and mappings.
    static bool IsRefusedForConditionOnly(SemanticProducedEvent produced, SemanticCommand command, SemanticApplicationContext context) =>
        !SemanticConditionArithmetic.Uses(produced.When) && !HasRenderableProductionCondition(produced, command, context) &&
        HasRenderableProductionShape(produced with { When = null }, command, context);

    // A production whose destination and mappings render is refused only for its shape (a condition, duplicate tags, or an event type).
    static bool HasRenderableRouting(SemanticProducedEvent produced, SemanticCommand command, SemanticApplicationContext context) =>
        HandlerOwnsProduction(context, command) || (SemanticCommandEventEntries.IsResultV2(command)
            ? HasRenderableResultDestination(command, produced)
            : context.Events.TryGetValue(produced.EventContract, out var @event) && HasRenderableDestinationAndMappings(produced, command, @event, context));

    static ArtifactRenderDiagnostic UnsupportedArithmetic(SemanticCommand command) =>
        Error("STAGE-ESM-006", $"Produced event of command '{command.Name}' uses an unsupported {nameof(SemanticConditionOperand.Arithmetic)} operand shape. Use numeric scalar operands with arithmetic on the left of the comparison.", command.Id);

    static ArtifactRenderDiagnostic UnrenderableCondition(SemanticProducedEvent produced, SemanticCommand command, SemanticApplicationContext context)
    {
        string[] names = [.. UnrenderableComparisons(produced.When!, command, context)
            .SelectMany(comparison => new[] { comparison.Left.Property, comparison.Right.Property })
            .SelectMany(id => command.Properties.Where(property => property.Id == id))
            .Select(property => $"'{property.Name}'")
            .Distinct(StringComparer.Ordinal)];
        var operands = names.Length == 0 ? string.Empty : $" on {string.Join(" and ", names)}";
        return Error("STAGE-ESM-006", $"Produced event '{context.Events[produced.EventContract].Name}' of command '{command.Name}' has a production condition{operands} that cannot be rendered. Compare required single values of the same type, and order only numbers and dates.", command.Id);
    }

    static IEnumerable<SemanticComparison> UnrenderableComparisons(SemanticCondition condition, SemanticCommand command, SemanticApplicationContext context) => condition switch
    {
        SemanticLogicalCondition logical => UnrenderableComparisons(logical.Left, command, context).Concat(UnrenderableComparisons(logical.Right, command, context)),
        SemanticComparison comparison when !CanRenderProductionCondition(comparison, command, context) => [comparison],
        _ => []
    };

    static ArtifactRenderDiagnostic UnrenderableProduction(SemanticCommand command) =>
        Error("STAGE-ESM-006", $"Produced event of command '{command.Name}' cannot be rendered without changing its destination or mappings.", command.Id);

    static bool HasUnallocatedDestination(SemanticApplicationContext context, SemanticCommand command, SemanticProducedEvent produced) =>
        !HandlerOwnsProduction(context, command) && SemanticDestinations.Of(command, produced) is null;

    // A refused handler replaces these checks; a renderable handler does not own its production's destination or mappings.
    static bool HandlerOwnsProduction(SemanticApplicationContext context, SemanticCommand command)
    {
        var classification = SemanticCommandHandlerAdmission.Classify(command, context.Request);
        return (classification.Kind is SemanticCommandHandlerAdmission.HandlerKind.Pending or SemanticCommandHandlerAdmission.HandlerKind.Foreign) &&
            !SemanticCommandHandlerAdmission.CanDegrade(command, context, classification);
    }

    static bool HasRenderableProductionShape(SemanticProducedEvent produced, SemanticCommand command, SemanticApplicationContext context) =>
        context.Events.TryGetValue(produced.EventContract, out var @event) && produced.Condition is null &&
        HasRenderableProductionCondition(produced, command, context) &&
        @event.Tags.Concat(produced.Tags).Distinct(StringComparer.Ordinal).Count() == @event.Tags.Length + produced.Tags.Length &&
        @event.Properties.All(property => TypeExists(context, property.Type, @event.Id) &&
            (!property.Type.IsOptional || SemanticIdentityDetailRendering.OptionalTargets(context, @event.Id).Contains(property.Id))) &&
        (HandlerOwnsProduction(context, command) || (SemanticCommandEventEntries.IsResultV2(command)
            ? HasRenderableResultDestination(command, produced)
            : HasRenderableDestinationAndMappings(produced, command, @event, context)));

    static bool HasRenderableResultDestination(SemanticCommand command, SemanticProducedEvent entry) =>
        SemanticDestinations.Of(command, entry) is SemanticOneOfExpression oneOf
            ? command.Properties.Any(property => property.Id == oneOf.CollectionProperty && property.Type.IsCollection &&
                property.Type.Kind is SemanticTypeReferenceKind.Primitive or SemanticTypeReferenceKind.Concept)
            : IsProperty(SemanticDestinations.Of(command, entry), SemanticExpressionRootKind.Command, EventSourceProperties(command));

    static bool HasRenderableDestinationAndMappings(SemanticProducedEvent produced, SemanticCommand command, SemanticEventContract @event, SemanticApplicationContext context) =>
        IsProperty(SemanticDestinations.Of(command, produced), SemanticExpressionRootKind.Command, EventSourceProperties(command)) &&
        !InvalidPayloadMappings(command, produced, @event, context.Application) &&
        HasRenderablePendingMappings(produced, command, @event, context);

    // A handler need not declare mappings for its payload, but authored mappings on a placeholder still need to be supported.
    static bool HasRenderablePendingMappings(SemanticProducedEvent produced, SemanticCommand command, SemanticEventContract @event, SemanticApplicationContext context) =>
        produced.Mappings.IsEmpty || SemanticCommandHandlerAdmission.DegradablePendingRequirement(command, context) is null ||
        produced.Mappings.All(mapping => @event.Properties.Any(property =>
            property.Id == mapping.TargetProperty && SupportsPayloadSource(mapping.Source, property.Type, command, context.Application)));

    // ESM v30 lets a production address any required, non-collection scalar command property as its event source, not only the identifier.
    static IEnumerable<SemanticId> EventSourceProperties(SemanticCommand command) =>
        command.Properties.Where(property => property.IsIdentifier ||
            (!property.Type.IsOptional && !property.Type.IsCollection && property.Type.Kind is SemanticTypeReferenceKind.Primitive or SemanticTypeReferenceKind.Concept))
            .Select(property => property.Id);

    static bool HasRenderableProductionCondition(SemanticProducedEvent produced, SemanticCommand command, SemanticApplicationContext context) =>
        produced.When is null || CanRenderProductionCondition(produced.When, command, context);

    static bool CanRenderProductionCondition(SemanticCondition condition, SemanticCommand command, SemanticApplicationContext context) =>
        SemanticConditionRendering.CanRender(condition, command.Properties, context, numericOrderingOnly: true, dates: true, arithmetic: true, namedValues: true, presence: true);

    static bool HasValidatedConcept(SemanticApplicationContext context, SemanticTypeReference type, HashSet<SemanticId> visited) =>
        type.Kind switch
        {
            SemanticTypeReferenceKind.Concept => !context.Concepts[type.Target].Validations.IsEmpty,
            SemanticTypeReferenceKind.CompositeType when visited.Add(type.Target) =>
                context.Types[type.Target].Properties.Any(_ => HasValidatedConcept(context, _.Type, visited)),
            _ => false
        };

    static bool HasOptionalRequiredConcept(SemanticApplicationContext context, SemanticTypeReference type, HashSet<SemanticId> visited)
    {
        if (type.Kind != SemanticTypeReferenceKind.CompositeType || !visited.Add(type.Target))
        {
            return false;
        }

        return context.Types[type.Target].Properties.Any(property =>
            HasUnsupportedOptionalConcept(context, property.Type) ||
            HasOptionalRequiredConcept(context, property.Type, visited));
    }
}
