// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Checks whether a coded specification error is a reproducible constraint rejection.
/// </summary>
internal static partial class SemanticSpecificationAdmission
{
    internal static string? ConstraintName(SemanticApplicationContext context, SemanticSpecification specification)
    {
        if (specification.ThenErrors.IsEmpty || specification.GivenEvents.IsEmpty || specification.When is null)
        {
            return null;
        }

        var command = context.Commands[specification.When.Command];
        var error = specification.ThenErrors[0];
        var matches = context.Constraints.Select(_ => _.Constraint)
            .Where(constraint => SemanticProductionSelection.Taken(context.Application, command, specification).Any(produced => constraint.Targets.Any(target => target.EventContract == produced.EventContract)) &&
                (error.Code == constraint.Name ||
                (error.Code is null && error.Message == MessageFor(constraint) &&
                    specification.GivenEvents.Any(given => constraint.Targets.Any(target => target.EventContract == given.EventContract)))))
            .Select(_ => _.Name).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    static bool GivenEventsViolateConstraints(
        SemanticApplicationContext context, SemanticSpecification specification, IEnumerable<SemanticSpecificationEvent>? facts = null)
    {
        var givenEvents = facts ?? specification.GivenEvents;
        var sourcelessSource = new Lazy<string?>(() => GivenPlacementKey(context, specification));
        return context.Constraints.Any(selected => GivenEventsViolateConstraint(selected.Constraint, givenEvents, SourceOf));

        string? SourceOf(SemanticSpecificationEvent given) => given.EventSource is { } identity
            ? SemanticSpecificationEventSources.StorageKey(context, identity) : sourcelessSource.Value;
    }

    static bool GivenEventsViolateConstraint(
        SemanticConstraint constraint, IEnumerable<SemanticSpecificationEvent> givenEvents, Func<SemanticSpecificationEvent, string?> sourceOf)
    {
        var claims = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var given in givenEvents)
        {
            var target = constraint.Targets.FirstOrDefault(candidate => candidate.EventContract == given.EventContract);
            if (target is null && !constraint.ReleasedBy.Contains(given.EventContract)) continue;

            var source = sourceOf(given);
            if (source is null) return true; // An ambiguous placement cannot be seeded faithfully.

            var value = target is null ? null : GivenClaim(constraint, given, target.Properties.FirstOrDefault(), source);
            if (value is not null && (constraint.Kind == SemanticConstraintKind.UniqueEventOccurrence
                ? claims.ContainsKey(source)
                : constraint.Kind == SemanticConstraintKind.UniquePropertyValue && claims.Any(claim => claim.Key != source && claim.Value == value)))
            {
                return true;
            }

            claims.Remove(source);
            if (value is not null) claims.Add(source, value);
        }

        return false;
    }

    static string? GivenClaim(SemanticConstraint constraint, SemanticSpecificationEvent given, SemanticId property, string source)
    {
        if (constraint.Kind == SemanticConstraintKind.UniqueEventOccurrence) return source;
        if (given.Values.FirstOrDefault(value => value.TargetProperty == property)?.Value is not SemanticTextValue text) return null;
        return constraint.IgnoreCasing ? text.Value.ToLowerInvariant() : text.Value;
    }

    static string? GivenPlacementKey(SemanticApplicationContext context, SemanticSpecification specification)
    {
        try
        {
            var action = SemanticSpecificationEventSources.ActionSource(context.Application, specification, InvokedCommand(context, specification));
            return action is null ? SemanticSourcelessGivens.NoActionSource(specification) : SemanticSpecificationEventSources.StorageKey(context, action);
        }
        catch (Exception exception) when (exception is UnsupportedSemanticRendering or InvalidSemanticContract)
        {
            return null;
        }
    }

    static bool ConstraintHistoryCanDiverge(SemanticApplicationContext context, SemanticSpecification specification, SemanticCommand command)
    {
        var sourceless = specification.GivenEvents.Where(given => given.EventSource is null).Select(given => given.EventContract).ToHashSet();
        if (sourceless.Count == 0 || command.Produces.Length < 2) return false;

        var targets = context.Constraints.Select(selected => selected.Constraint)
            .Where(constraint => constraint.Targets.Any(target => sourceless.Contains(target.EventContract)) || constraint.ReleasedBy.Any(sourceless.Contains))
            .SelectMany(constraint => constraint.Targets.Select(target => target.EventContract)).ToHashSet();
        if (!command.Produces.Skip(1).Any(produced => targets.Contains(produced.EventContract))) return false;

        try
        {
            var taken = SemanticProductionSelection.Taken(context.Application, command, specification);
            if (!taken.Skip(1).Any(produced => targets.Contains(produced.EventContract))) return false;

            // The reference attributes sourceless history to each constrained candidate; the scenario replays it only on the first stream.
            var sources = SemanticSourcelessGivens.DestinationSources(specification.When!, command, taken);
            if (sources is null || sources[0] is not { } first || SemanticSpecificationEventSources.StorageKey(context, first) is not { } stream) return true;

            for (var index = 1; index < taken.Length; index++)
            {
                if (targets.Contains(taken[index].EventContract) &&
                    (sources[index] is not { } source || !Equals(first.Value, source.Value) ||
                        !string.Equals(stream, SemanticSpecificationEventSources.StorageKey(context, source), StringComparison.Ordinal)))
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception exception) when (exception is UnsupportedSemanticRendering or InvalidSemanticContract)
        {
            return true;
        }
    }

    static bool HasRenderableErrors(SemanticApplicationContext context, SemanticSpecification specification, SemanticCommand? command) =>
        specification.ThenErrors.All(error => (SemanticValidationRendering.SafeMessage(error.Message) ||
            (error.Code is null && error.Message?.StartsWith("$strings.", StringComparison.Ordinal) == true &&
             context.Strings?.Contains(error.Message) == true && command is not null &&
             (command.Validations.Any(rule => rule.Message == error.Message) ||
              command.Requirements.Any(requirement => requirement.Message == error.Message) ||
              context.Application.Concepts.Any(concept => concept.Validations.Any(rule => rule.Message == error.Message))))) &&
            (error.Code is null || IsConstraintViolation(context, specification, command, error)));

    static string MessageFor(SemanticConstraint constraint) => constraint.Message ?? (constraint.Kind == SemanticConstraintKind.UniquePropertyValue
        ? $"Constraint '{constraint.Name}' is violated: another event source already holds the constrained value."
        : $"Constraint '{constraint.Name}' is violated: the event source already has the constrained event.");

    static bool IsConstraintViolation(
        SemanticApplicationContext context,
        SemanticSpecification specification,
        SemanticCommand? command,
        SemanticSpecificationError error)
    {
        if (command is null || specification.GivenEvents.IsEmpty)
        {
            return false;
        }

        var constraint = context.Constraints.Select(_ => _.Constraint).SingleOrDefault(_ => _.Name == error.Code);
        if (constraint is null || !SemanticProductionSelection.Taken(context.Application, command, specification).Any(produced => constraint.Targets.Any(target => target.EventContract == produced.EventContract)))
        {
            return false;
        }

        return error.Message is null || string.Equals(error.Message, MessageFor(constraint), StringComparison.Ordinal);
    }
}
