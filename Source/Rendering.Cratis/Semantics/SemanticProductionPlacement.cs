// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Selects the productions a command under test takes when placing its sourceless givens, shared by rendering and execution.
/// </summary>
/// <remarks>
/// A command whose date inputs, clock, zone or condition arithmetic is invalid is rejected before it appends, so it takes no production.
/// Admission keeps every production in those cases instead; placement must follow the rejection so both paths choose the same stream.
/// </remarks>
internal static class SemanticProductionPlacement
{
    /// <summary>
    /// Gets the productions the specification's command takes before any given is placed.
    /// </summary>
    /// <param name="application">The application.</param>
    /// <param name="command">The command the specification executes.</param>
    /// <param name="specification">The command specification.</param>
    /// <param name="select">Evaluates the production conditions when the command is not rejected first.</param>
    /// <returns>The taken productions, or none when the command is rejected before appending.</returns>
    internal static ImmutableArray<SemanticProducedEvent> Taken(SemanticApplication application, SemanticCommand command, SemanticSpecification specification, Func<IEnumerable<SemanticProducedEvent>> select)
    {
        if (SemanticDateComparisons.CheckInputs(application, command, specification.When!.Values) is not null || ClockRejects(application, command, specification)) return [];

        try
        {
            return [.. select()];
        }
        catch (Exception exception) when (exception is InvalidSemanticContract || exception.Message == SemanticCommandClockSupport.OffsetOutsideRange)
        {
            return [];
        }
    }

    static bool ClockRejects(SemanticApplication application, SemanticCommand command, SemanticSpecification specification)
    {
        if (!SemanticCommandClockSupport.Uses(command)) return false;
        if (!SemanticSpecificationClock.TryGetOccurrence(specification, out var instant)) return true;
        var (zone, _) = SemanticCommandClockSupport.RuntimeZone(application, command, specification.GivenTimeZone);
        return zone is null || SemanticCommandClockSupport.OffsetOverflows(command, instant, zone);
    }
}
