// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Compares portable scalar production operands for rendering and runtime admission.
/// </summary>
internal static class SemanticProductionComparison
{
    static readonly Dictionary<SemanticComparisonOperator, Func<decimal, decimal, bool>> _ordering =
        new()
        {
            [SemanticComparisonOperator.GreaterThan] = (left, right) => left > right,
            [SemanticComparisonOperator.GreaterThanOrEqual] = (left, right) => left >= right,
            [SemanticComparisonOperator.LessThan] = (left, right) => left < right,
            [SemanticComparisonOperator.LessThanOrEqual] = (left, right) => left <= right
        };

    internal static ImmutableArray<SemanticProducedEvent> Taken(SemanticApplication application, SemanticCommand command, SemanticSpecification specification) =>
        SemanticCommandClockSupport.Supports(application, command)
            ? Taken(application, command, specification, SemanticCommandClockSupport.FixedZone(application, command))
            : command.Produces;

    internal static ImmutableArray<SemanticProducedEvent> TakenAtRuntime(SemanticApplication application, SemanticCommand command, SemanticSpecification specification)
    {
        if (!SemanticCommandClockSupport.SupportsAtRuntime(application, command)) return command.Produces;
        var (zone, _) = SemanticCommandClockSupport.RuntimeZone(application, command, specification.GivenTimeZone);

        // A missing or invalid context zone rejects the command before it reaches any production.
        return zone is null ? [] : Taken(application, command, specification, zone);
    }

    internal static bool Compare(SemanticComparison comparison, IReadOnlyDictionary<SemanticId, SemanticValue> values, (Func<Exception> Nonnumeric, Func<Exception> Unknown) errors, IReadOnlyDictionary<SemanticId, SemanticPrimitiveType>? dateTypes = null) =>
        Compare(comparison, values, errors, (dateTypes, null));

    internal static bool Compare(SemanticComparison comparison, IReadOnlyDictionary<SemanticId, SemanticValue> values, (Func<Exception> Nonnumeric, Func<Exception> Unknown) errors, (IReadOnlyDictionary<SemanticId, SemanticPrimitiveType>? Dates, DateTimeOffset? Clock) inputs)
        => Compare(comparison, values, errors, (inputs.Dates, inputs.Clock, "UTC"));

    internal static bool Compare(SemanticComparison comparison, IReadOnlyDictionary<SemanticId, SemanticValue> values, (Func<Exception> Nonnumeric, Func<Exception> Unknown) errors, (IReadOnlyDictionary<SemanticId, SemanticPrimitiveType>? Dates, DateTimeOffset? Clock, string Zone) inputs)
    {
        // Presence is decided before any comparison by type: it never looks at the value.
        if (SemanticPresenceTests.IsTest(comparison)) return SemanticPresenceTests.Holds(comparison, values);
        if (!comparison.Left.Arithmetic.IsDefault) return SemanticConditionArithmetic.Compare(comparison, values);
        if (SemanticCommandClockSupport.Uses(comparison))
        {
            var calendar = new Calendar(inputs.Clock, inputs.Zone, errors.Unknown);
            var date = DateComparison(comparison);
            return CompareValues(comparison.Operator, calendar.Value(comparison.Left, values, date), calendar.Value(comparison.Right, values, date), errors);
        }
        if (inputs.Dates?.ContainsKey(comparison.Left.Property) == true)
        {
            return SemanticConditionEvaluator.Evaluate(comparison, values, inputs.Dates);
        }

        var left = Operand(comparison.Left, values);
        var right = Operand(comparison.Right, values);

        return CompareValues(comparison.Operator, left, right, errors);
    }

    static ImmutableArray<SemanticProducedEvent> Taken(SemanticApplication application, SemanticCommand command, SemanticSpecification specification, string zone)
    {
        if (specification.When is not { } when) return command.Produces;
        if (!SemanticSpecificationClock.TryGetOccurrence(specification, out var instant) && SemanticCommandClockSupport.Uses(command)) return command.Produces;
        var grouped = when.Values.Concat(when.GeneratedValues).GroupBy(value => value.TargetProperty).ToArray();
        if (grouped.Any(group => group.Count() != 1)) return command.Produces;
        var values = grouped.ToDictionary(group => group.Key, group => group.Single().Value);

        // Let execution report missing inputs (including generated fixtures) rather than guessing at reachability.
        if (command.Produces.Any(produced => HasMissingOperand(produced.When, command, values))) return command.Produces;

        var dates = SemanticDateComparisons.Participants(application, command);
        return EvaluateProductions(command, values, (dates, instant, zone));
    }

    static ImmutableArray<SemanticProducedEvent> EvaluateProductions(SemanticCommand command, IReadOnlyDictionary<SemanticId, SemanticValue> values, (IReadOnlyDictionary<SemanticId, SemanticPrimitiveType> Dates, DateTimeOffset Clock, string Zone) inputs)
    {
        try
        {
            return [.. command.Produces.Where(produced => produced.When is null || Holds(produced.When, values, (inputs.Dates, inputs.Clock, inputs.Zone)))];
        }
        catch (InvalidSemanticContract exception) when (exception is InvalidClockValueOffset or InvalidConditionArithmetic)
        {
            // Evaluation reports a contract rejection before any production is appended.
            return [];
        }
        catch (InvalidSemanticContract) when (SemanticCommandClockSupport.OffsetOverflows(command, inputs.Clock, inputs.Zone))
        {
            // Reachability is only an admission check; evaluation reports an out-of-range occurrence.
            return command.Produces;
        }
    }

    static bool CompareValues(SemanticComparisonOperator operation, SemanticValue? left, SemanticValue? right, (Func<Exception> Nonnumeric, Func<Exception> Unknown) errors) =>
        operation switch
        {
            SemanticComparisonOperator.Equal => Equals(left, right),
            SemanticComparisonOperator.NotEqual => !Equals(left, right),
            _ => CompareNumbers(operation, left, right, errors)
        };

    static bool DateComparison(SemanticComparison comparison) => comparison.Left.DateOf || comparison.Right.DateOf ||
        IsDate(comparison.Left.Clock) || IsDate(comparison.Right.Clock);

    static bool IsDate(SemanticClockOperand? clock) => clock is { Kind: SemanticClockKind.Today } or { DateOf: true };

    static bool Holds(SemanticCondition condition, IReadOnlyDictionary<SemanticId, SemanticValue> values, (IReadOnlyDictionary<SemanticId, SemanticPrimitiveType> Dates, DateTimeOffset? Clock, string Zone) inputs) => condition switch
    {
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.And } logical => Holds(logical.Left, values, inputs) && Holds(logical.Right, values, inputs),
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.Or } logical => Holds(logical.Left, values, inputs) || Holds(logical.Right, values, inputs),
        SemanticComparison comparison => TakenComparison(comparison, values, inputs),
        _ => true
    };

    static bool HasMissingOperand(SemanticCondition? condition, SemanticCommand command, IReadOnlyDictionary<SemanticId, SemanticValue> values) => condition switch
    {
        SemanticLogicalCondition logical => HasMissingOperand(logical.Left, command, values) || HasMissingOperand(logical.Right, command, values),
        SemanticComparison comparison when SemanticPresenceTests.IsAnswered(comparison, command) => false,
        SemanticComparison comparison => SemanticConditionArithmetic.Operands(comparison).Any(operand => Missing(operand, values)),
        _ => false
    };

    static bool Missing(SemanticConditionOperand operand, IReadOnlyDictionary<SemanticId, SemanticValue> values) =>
        operand.Property.IsSet && !values.ContainsKey(operand.Property);

    static bool TakenComparison(SemanticComparison comparison, IReadOnlyDictionary<SemanticId, SemanticValue> values, (IReadOnlyDictionary<SemanticId, SemanticPrimitiveType> Dates, DateTimeOffset? Clock, string Zone) inputs) =>
        comparison.Left.Read is not null || comparison.Right.Read is not null || Compare(
            comparison,
            values,
            (static () => new InvalidSemanticContract("A numeric comparison requires two numbers."), static () => new InvalidSemanticContract("Unknown comparison operator.")),
            inputs);

    static SemanticValue? Operand(SemanticConditionOperand operand, IReadOnlyDictionary<SemanticId, SemanticValue> values) =>
        operand.Property.IsSet ? values[operand.Property] : operand.Value;

    static bool CompareNumbers(SemanticComparisonOperator comparison, SemanticValue? left, SemanticValue? right, (Func<Exception> Nonnumeric, Func<Exception> Unknown) errors)
    {
        if (left is not SemanticNumberValue a || right is not SemanticNumberValue b) throw errors.Nonnumeric();
        if (!_ordering.TryGetValue(comparison, out var compare)) throw errors.Unknown();

        return compare(a.Value, b.Value);
    }

    sealed class Calendar
    {
        readonly DateTimeOffset? _instant;
        readonly TimeZoneInfo _zone;
        readonly Func<Exception> _error;

        internal Calendar(DateTimeOffset? instant, string zone, Func<Exception> error)
        {
            _instant = instant;
            _error = error;
            if (!SemanticCommandClockSupport.Iana(zone)) throw error();
            _zone = TimeZoneInfo.FindSystemTimeZoneById(zone);
        }

        internal SemanticValue Value(SemanticConditionOperand operand, IReadOnlyDictionary<SemanticId, SemanticValue> values, bool date)
        {
            if (operand.Read is not null) throw _error();
            if (operand.Clock is { } clock)
            {
                if (clock.AmountFrom is null) return Clock(clock);
                var offset = SemanticClockValueOffset.Evaluate(clock, _instant ?? throw _error(), _zone, values);
                return SemanticValue.Number(date ? ParseDate(offset).DayNumber : Instant(offset).UtcTicks);
            }
            var value = Operand(operand, values);
            if (operand.DateOf) return SemanticValue.Number(Date(Instant(value)).DayNumber);
            return SemanticValue.Number(date ? ParseDate(value).DayNumber : Instant(value).UtcTicks);
        }

        SemanticValue Clock(SemanticClockOperand clock)
        {
            var instant = _instant ?? throw _error();
            if (!SemanticCommandClockSupport.OffsetFits(clock, instant, _zone)) throw _error();
            if (clock.Kind == SemanticClockKind.Today) return SemanticValue.Number(Date(instant).AddDays(clock.Amount).DayNumber);
            if (clock.Kind != SemanticClockKind.Now) throw _error();
            var offset = Offset(clock, instant);
            return SemanticValue.Number(clock.DateOf ? Date(offset).DayNumber : offset.UtcTicks);
        }

        DateTimeOffset Offset(SemanticClockOperand clock, DateTimeOffset instant) => clock.Unit switch
        {
            SemanticClockUnit.Day => instant.AddHours(24d * clock.Amount),
            SemanticClockUnit.Hour => instant.AddHours(clock.Amount),
            SemanticClockUnit.Minute => instant.AddMinutes(clock.Amount),
            _ => throw _error()
        };

        DateTimeOffset Instant(SemanticValue? value) =>
            value is SemanticTextValue text && SemanticDateComparisons.TryParseInstant(text.Value, out var instant) ? instant : throw _error();

        DateOnly ParseDate(SemanticValue? value) =>
            value is SemanticTextValue text && DateOnly.TryParseExact(text.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : throw _error();

        DateOnly Date(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, _zone).DateTime);
    }
}
