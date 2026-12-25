// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Selects command productions with the reference evaluator's scalar condition semantics.
/// </summary>
internal static class SemanticProductionSelection
{
    internal static ImmutableArray<SemanticProducedEvent> Taken(SemanticApplication application, SemanticCommand command, SemanticSpecification specification) =>
        SemanticCommandClockSupport.ContextMember(command) is not null
            ? SemanticProductionComparison.TakenAtRuntime(application, command, specification)
            : Taken(application, command, specification.When!.Values.Concat(specification.When.GeneratedValues), SemanticSpecificationClock.TryGet(specification, out var instant) ? instant : null);

    internal static ImmutableArray<SemanticProducedEvent> Taken(SemanticApplication application, SemanticCommand command, IEnumerable<SemanticPropertyValue> values, DateTimeOffset? clock = null)
    {
        if (SemanticCommandEventEntries.IsResultV2(command)) return SemanticCommandEventEntries.For(command);
        if (IsUnconditional(command) || HasReadCondition(command)) return command.Produces;

        // Selection precedes admission. Keep every clock branch until an authored instant and supported shape are available.
        if (ClockRequiresAdmission(application, command, clock)) return command.Produces;

        // An offset-less DateTime input is rejected before any condition runs; selection keeps every production, as the Host does.
        var supplied = values.ToArray();
        if (SemanticDateComparisons.CheckInputs(application, command, supplied) is not null) return command.Produces;
        var inputs = supplied.ToDictionary(value => value.TargetProperty, value => value.Value);
        var dateTypes = SemanticDateComparisons.Participants(application, command);
        var zone = command.Calendar?.TimeZone ?? application.TimeZone?.Id ?? "UTC";

        try
        {
            return [.. command.Produces.Where(produced => produced.When is null || Holds(produced.When, inputs, (dateTypes, clock, zone)))];
        }
        catch (InvalidConditionArithmetic)
        {
            // Evaluation rejects before appending any of the selected productions.
            return [];
        }
    }

    // A condition over a protected read is refused by admission, which reports it; selection must not fail before that.
    internal static bool ReadsView(SemanticCondition condition) => SemanticSourcelessGivens.ConditionReadsView(condition);

    internal static IEnumerable<SemanticId> Properties(SemanticCondition condition) => condition switch
    {
        SemanticLogicalCondition logical => Properties(logical.Left).Concat(Properties(logical.Right)),
        SemanticComparison comparison => SemanticConditionArithmetic.Operands(comparison).Where(operand => operand.Clock is null && operand.Property.IsSet).Select(operand => operand.Property),
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticCondition), condition.GetType().Name)
    };

    // The properties whose omission leaves the condition undecided: an omitted input answers a presence test.
    internal static IEnumerable<SemanticId> RequiredProperties(SemanticCondition condition, SemanticCommand command) => condition switch
    {
        SemanticLogicalCondition logical => RequiredProperties(logical.Left, command).Concat(RequiredProperties(logical.Right, command)),
        SemanticComparison comparison when SemanticPresenceTests.IsAnswered(comparison, command) => [],
        _ => Properties(condition)
    };

    static bool IsUnconditional(SemanticCommand command) => command.Produces.All(produced => produced.When is null);

    static IEnumerable<SemanticCondition> Conditions(SemanticCommand command) => command.Produces.Select(produced => produced.When).OfType<SemanticCondition>();

    static bool HasReadCondition(SemanticCommand command) => Conditions(command).Any(ReadsView);

    static bool ClockRequiresAdmission(SemanticApplication application, SemanticCommand command, DateTimeOffset? clock) =>
        Conditions(command).Any(SemanticCommandClockSupport.Uses) &&
        (clock is null || !SemanticCommandClockSupport.Supports(application, command));

    static bool Holds(SemanticCondition condition, IReadOnlyDictionary<SemanticId, SemanticValue> values, (IReadOnlyDictionary<SemanticId, SemanticPrimitiveType> Dates, DateTimeOffset? Clock, string Zone) inputs) => condition switch
    {
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.And } logical => Holds(logical.Left, values, inputs) && Holds(logical.Right, values, inputs),
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.Or } logical => Holds(logical.Left, values, inputs) || Holds(logical.Right, values, inputs),
        SemanticComparison comparison => Compare(comparison, values, inputs),
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticCondition), condition.GetType().Name)
    };

    // A view is not an input of the command specification; admission refuses the condition, so selection takes the production.
    static bool Compare(SemanticComparison comparison, IReadOnlyDictionary<SemanticId, SemanticValue> values, (IReadOnlyDictionary<SemanticId, SemanticPrimitiveType> Dates, DateTimeOffset? Clock, string Zone) inputs) =>
        comparison.Left.Read is not null || comparison.Right.Read is not null || SemanticProductionComparison.Compare(
            comparison,
            values,
            (() => UnsupportedSemanticRendering.For(nameof(SemanticComparison), comparison.Operator), () => UnsupportedSemanticRendering.For(nameof(SemanticComparisonOperator), comparison.Operator)),
            inputs);
}
