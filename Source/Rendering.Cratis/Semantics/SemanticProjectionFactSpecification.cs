// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Recognises a specification that only projects facts: events given as history, optionally one more event appended
/// directly, and the read model state that follows. No command runs and no reaction is asked to settle.
/// </summary>
/// <remarks>
/// The append is the last projected fact. It stays separate when seeds, audit identity or sourceless history need
/// the authored action. These cases do not need the reaction scenarios, which do not materialize read models.
/// </remarks>
internal static class SemanticProjectionFactSpecification
{
    /// <summary>
    /// Lowers a projection-only specification without discarding a source needed by its fixtures.
    /// </summary>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="specification">The authored specification.</param>
    /// <param name="lowered">The specification to render as projected facts.</param>
    /// <returns>True when the specification asserts only projected read-model state over facts.</returns>
    public static bool TryLower(SemanticApplicationContext context, SemanticSpecification specification, [NotNullWhen(true)] out SemanticSpecification? lowered)
    {
        lowered = null;
        if (specification.When is not null || specification.WhenRedelivered is not null || specification.WhenCapture is not null ||
            specification.WhenTrigger is not null || specification.WhenClock is not null ||
            (specification.ThenReadModels.IsEmpty && specification.ThenAbsentReadModels.IsEmpty) || !specification.ThenEvents.IsEmpty || specification.ThenNoEvents ||
            specification.ThenEventsInAnyOrder || !specification.ThenQueries.IsEmpty || !specification.ThenErrors.IsEmpty ||
            specification.ThenDenied || specification.ThenReturns is not null)
        {
            return false;
        }

        if (specification.WhenAppended is not { } appended)
        {
            lowered = specification;
            return true;
        }

        // An event the specification's own slice reacts to would have to be settled; an event an append-time constraint governs would have to be refused.
        // Another slice's reactions do not run in this specification (Screenplay decision 0115).
        if (SemanticSpecificationAdmission.EventReactionTriggers(context, specification).Any(trigger => trigger.Source == appended.EventContract) ||
            context.Constraints.Any(selected => selected.Constraint.Targets.Any(target => target.EventContract == appended.EventContract)))
        {
            return false;
        }

        var needsAppendSource = appended.EventSource is not null && specification.GivenEvents.Any(given => given.EventSource is null);
        lowered = specification is { GivenReadModels.IsEmpty: true, GivenIdentity: null } && !needsAppendSource
            ? WithAppendedFact(specification) : specification;
        return true;
    }

    internal static SemanticSpecification WithAppendedFact(SemanticSpecification specification) =>
        specification.WhenAppended is not { } appended ? specification : specification with
        {
            WhenAppended = null,
            GivenEvents = specification.GivenEvents.Add(new(appended.EventContract, appended.Values) { EventSource = appended.EventSource, Route = appended.Route })
        };
}
