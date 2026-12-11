// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Evaluates a value-backed offset against an already resolved decision clock.</summary>
internal static class SemanticClockValueOffset
{
    internal static SemanticValue Evaluate(SemanticClockOperand operand, DateTimeOffset instant, TimeZoneInfo zone, IReadOnlyDictionary<SemanticId, SemanticValue> values, IReadOnlyDictionary<string, IReadOnlyDictionary<SemanticId, SemanticValue>>? reads = null)
    {
        var reference = operand.AmountFrom!;
        var path = reference.Read is { } read ? $"{read}.{reference.Property}" : reference.Property.ToString();
        var inputs = reference.Read is { } alias ? reads?.GetValueOrDefault(alias) : values;
        var amount = inputs?.GetValueOrDefault(reference.Property) switch
        {
            null or SemanticNullValue => throw new InvalidClockValueOffset(path, "is null"),
            SemanticNumberValue { Value: < 0 } => throw new InvalidClockValueOffset(path, "is negative"),
            SemanticNumberValue number => number.Value,
            _ => throw new InvalidClockValueOffset(path, "is not numeric")
        };
        if (operand.Kind == SemanticClockKind.Today && decimal.Truncate(amount) != amount)
        {
            throw new InvalidClockValueOffset(path, "must be whole for 'today'");
        }

        try
        {
            if (operand.Kind == SemanticClockKind.Today) return Date(LocalDate(instant, zone).AddDays(checked((int)amount * operand.Amount)));
            var offset = instant.ToUniversalTime().AddTicks(checked((long)(amount * SemanticCommandClockSupport.TicksPerUnit(operand.Unit) * operand.Amount)));
            return operand.DateOf ? Date(LocalDate(offset, zone)) : SemanticValue.Text(offset.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or OverflowException)
        {
            throw new InvalidClockValueOffset(path, "is out of range");
        }
    }

    static DateOnly LocalDate(DateTimeOffset instant, TimeZoneInfo zone) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);

    static SemanticValue Date(DateOnly date) => SemanticValue.Text(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
}

/// <summary>A command request could not supply a valid unsigned clock amount.</summary>
/// <param name="path">The command member or protected read path.</param>
/// <param name="problem">The amount's contract violation.</param>
internal sealed class InvalidClockValueOffset(string path, string problem) : InvalidSemanticContract($"Clock offset '{path}' {problem}.");
