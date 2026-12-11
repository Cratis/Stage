// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Specifications.Commands;

/// <summary>Evaluates a command's calendar from its authored receipt instant.</summary>
internal sealed class SemanticCommandClock
{
    static readonly Dictionary<SemanticComparisonOperator, Func<int, bool>> _comparisons = new()
    {
        [SemanticComparisonOperator.Equal] = order => order == 0,
        [SemanticComparisonOperator.NotEqual] = order => order != 0,
        [SemanticComparisonOperator.GreaterThan] = order => order > 0,
        [SemanticComparisonOperator.GreaterThanOrEqual] = order => order >= 0,
        [SemanticComparisonOperator.LessThan] = order => order < 0,
        [SemanticComparisonOperator.LessThanOrEqual] = order => order <= 0
    };

    readonly DateTimeOffset _instant;
    readonly TimeZoneInfo _zone;

    internal SemanticCommandClock(DateTimeOffset instant, string zone)
    {
        _instant = instant.ToUniversalTime();
        _zone = ResolveZone(zone);
    }

    internal static SemanticCommandClock? For(SemanticApplication application, SemanticCommand command, SemanticSpecification specification)
    {
        if (!SemanticCommandClockSupport.Uses(command)) return null;
        var instant = SemanticRunContext.OccurrenceOf(specification) ?? throw new InvalidSemanticContract(SemanticUtcNow.MissingOccurrence);
        return new(instant, Zone(application, command, specification));
    }

    internal static string Zone(SemanticApplication application, SemanticCommand command, SemanticSpecification specification)
    {
        var (zone, failure) = SemanticCommandClockSupport.RuntimeZone(application, command, specification.GivenTimeZone);
        return zone ?? throw new InvalidSemanticContract(failure!);
    }

    internal SemanticValue Value(SemanticClockOperand clock)
    {
        if (!SemanticCommandClockSupport.OffsetFits(clock, _instant, _zone)) throw new UnsupportedSemanticMapping(SemanticCommandClockSupport.OffsetOutsideRange);
        if (clock.Kind == SemanticClockKind.Today)
        {
            if (clock.Unit != SemanticClockUnit.Day || clock.DateOf) throw new UnsupportedSemanticMapping();
            return Text(Date(_instant).AddDays(clock.Amount));
        }
        if (clock.Kind != SemanticClockKind.Now) throw new UnsupportedSemanticMapping();
        var offset = Offset(clock);
        return clock.DateOf ? Text(Date(offset)) : SemanticValue.Text(offset.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
    }

    internal SemanticValue DateOf(SemanticValue value) => value is SemanticTextValue text && SemanticDateComparisons.TryParseInstant(text.Value, out var instant)
        ? Text(Date(instant))
        : throw new InvalidSemanticContract("'date of' requires a date-time with an explicit offset.");

    internal bool Compare(SemanticComparison comparison, IReadOnlyDictionary<SemanticId, SemanticValue> values, IReadOnlyDictionary<string, IReadOnlyDictionary<SemanticId, SemanticValue>>? reads = null)
    {
        var clock = comparison.Left.Clock ?? comparison.Right.Clock;
        var primitive = comparison.Left.DateOf || comparison.Right.DateOf || IsDate(clock) ? SemanticPrimitiveType.Date : SemanticPrimitiveType.DateTime;
        var order = SemanticDateComparisons.Compare(Resolve(comparison.Left, values, reads), Resolve(comparison.Right, values, reads), primitive);
        return _comparisons.TryGetValue(comparison.Operator, out var predicate) ? predicate(order) : throw new UnsupportedSemanticMapping();
    }

    internal SemanticRuleCheck Check(SemanticValidationRule rule, SemanticValue value, IReadOnlyDictionary<SemanticId, SemanticValue> values) => SemanticDateComparisons.Check(
        rule with { ClockOperand = null, Operand = Value(rule.ClockOperand!, values) },
        value,
        IsDate(rule.ClockOperand) ? SemanticPrimitiveType.Date : SemanticPrimitiveType.DateTime);

    static bool IsDate(SemanticClockOperand? clock) => clock is { Kind: SemanticClockKind.Today } or { DateOf: true };

    static TimeZoneInfo ResolveZone(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw InvalidZone(id);
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)) throw InvalidZone(id);
        if (id != "UTC" && !zone.HasIanaId) throw InvalidZone(id);
        return zone;
    }

    static InvalidSemanticContract InvalidZone(string id) => new($"The calendar time zone '{id}' is not a known IANA time zone.");

    static SemanticValue Text(DateOnly date) => SemanticValue.Text(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    SemanticValue Resolve(SemanticConditionOperand operand, IReadOnlyDictionary<SemanticId, SemanticValue> values, IReadOnlyDictionary<string, IReadOnlyDictionary<SemanticId, SemanticValue>>? reads)
    {
        var value = operand.Clock is { } clock ? Value(clock, values, reads) : operand.Value ?? values[operand.Property];
        return operand.DateOf ? DateOf(value) : value;
    }

    SemanticValue Value(SemanticClockOperand operand, IReadOnlyDictionary<SemanticId, SemanticValue> values, IReadOnlyDictionary<string, IReadOnlyDictionary<SemanticId, SemanticValue>>? reads = null) =>
        operand.AmountFrom is null ? Value(operand) : SemanticClockValueOffset.Evaluate(operand, _instant, _zone, values, reads);

    DateTimeOffset Offset(SemanticClockOperand clock) => clock.Unit switch
    {
        SemanticClockUnit.Day => _instant.AddHours(24d * clock.Amount),
        SemanticClockUnit.Hour => _instant.AddHours(clock.Amount),
        SemanticClockUnit.Minute => _instant.AddMinutes(clock.Amount),
        _ => throw new UnsupportedSemanticMapping()
    };

    DateOnly Date(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, _zone).DateTime);
}
