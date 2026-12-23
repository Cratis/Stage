// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Validates authored occurrence clocks without broadening the generated command-clock contract.
/// </summary>
internal static class SemanticSpecificationClock
{
    /// <summary>
    /// Reads a generated command scenario's canonical UTC clock at or after the Unix epoch with millisecond precision.
    /// </summary>
    /// <param name="specification">The specification.</param>
    /// <param name="instant">The admitted occurrence time.</param>
    /// <returns>Whether the command specification supplies an admitted clock.</returns>
    internal static bool TryGet(SemanticSpecification specification, out DateTimeOffset instant)
    {
        instant = default;

        return specification.When is not null && specification.WhenClock is null && TryParse(specification.GivenClock, out instant);
    }

    /// <summary>
    /// Reads the authored occurrence clock for an independent command, append, redelivery or trigger scenario.
    /// </summary>
    /// <param name="specification">The specification with exactly one supported action and no capture fixtures.</param>
    /// <param name="instant">The canonical UTC occurrence, at or after the Unix epoch with millisecond precision.</param>
    /// <returns>Whether the scenario supplies an admitted clock; absence never supplies the current time.</returns>
    internal static bool TryGetOccurrence(SemanticSpecification specification, out DateTimeOffset instant)
    {
        instant = default;
        return Actions(specification) == 1 && specification.WhenClock is null &&
            specification.WhenCapture is null && specification.GivenCaptures.IsDefaultOrEmpty && TryParse(specification.GivenClock, out instant);
    }

    /// <summary>
    /// Reads the authored clock of a scenario that only asserts query results, which has no action to occur at.
    /// </summary>
    /// <param name="specification">The specification with query expectations and no action or capture fixtures.</param>
    /// <param name="instant">The canonical UTC clock, at or after the Unix epoch with millisecond precision.</param>
    /// <returns>Whether the query scenario supplies an admitted clock; absence never supplies the current time.</returns>
    internal static bool TryGetQueryClock(SemanticSpecification specification, out DateTimeOffset instant)
    {
        instant = default;
        return Actions(specification) == 0 && !specification.ThenQueries.IsDefaultOrEmpty &&
            specification.GivenCaptures.IsDefaultOrEmpty && TryParse(specification.GivenClock, out instant);
    }

    /// <summary>
    /// Reads the authored occurrence for events given to an action-less projection or query specification.
    /// </summary>
    /// <param name="specification">The specification.</param>
    /// <param name="instant">The admitted occurrence time shared by the given events.</param>
    /// <returns>Whether the view specification supplies an admitted clock.</returns>
    internal static bool TryGetViewOccurrence(SemanticSpecification specification, out DateTimeOffset instant)
    {
        instant = default;
        return Actions(specification) == 0 && specification.GivenCaptures.IsDefaultOrEmpty &&
            !specification.GivenEvents.IsDefaultOrEmpty && specification.ThenEvents.IsEmpty &&
            (!specification.ThenReadModels.IsEmpty || !specification.ThenAbsentReadModels.IsEmpty || !specification.ThenQueries.IsEmpty) &&
            TryParse(specification.GivenClock, out instant);
    }

    /// <summary>
    /// Validates a single trigger action or a canonical clock advance, without admitting captures.
    /// </summary>
    /// <param name="specification">The automatic action fixture.</param>
    /// <param name="from">The given clock, or null for a trigger without a clock.</param>
    /// <param name="to">The target clock, or null for a trigger.</param>
    /// <returns>Whether the automatic action is admitted.</returns>
    internal static bool TryGetAutomaticAction(SemanticSpecification specification, out DateTimeOffset? from, out DateTimeOffset? to)
    {
        from = to = null;
        if (Actions(specification) != 1 || specification.WhenCapture is not null || !specification.GivenCaptures.IsDefaultOrEmpty) return false;
        if (specification.GivenClock is not null)
        {
            if (!TryParse(specification.GivenClock, out var given)) return false;
            from = given;
        }
        if (specification.WhenTrigger is not null) return true;
        if (from is null || !TryParse(specification.WhenClock, out var target) || target <= from) return false;
        to = target;

        return true;
    }

    static int Actions(SemanticSpecification specification) =>
        (specification.When is not null ? 1 : 0) + (specification.WhenAppended is not null ? 1 : 0) +
        (specification.WhenRedelivered is not null ? 1 : 0) + (specification.WhenTrigger is not null ? 1 : 0) +
        (specification.WhenClock is not null ? 1 : 0) + (specification.WhenCapture is not null ? 1 : 0);

    static bool TryParse(string? clock, out DateTimeOffset instant)
    {
        instant = default;

        return clock is not null &&
            DateTimeOffset.TryParseExact(
                clock,
                "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out instant) &&
            instant >= DateTimeOffset.UnixEpoch && instant.Ticks % TimeSpan.TicksPerMillisecond == 0;
    }
}
