// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Host;

// Reads the interval and scope that the facts of one constrained event claim. Mirrors the reference's reading, which is
// internal. A fact whose scope or interval cannot be read refuses the rebuild; no message carries a stored value.
internal sealed class SemanticRebuildIntervals
{
    readonly SemanticConstraint _constraint;
    readonly SemanticConstraintInterval _declared;
    readonly SemanticEventContract _event;
    readonly bool _isDate;
    readonly bool _hasPersonalLength;
    readonly ImmutableArray<ScopeProperty> _scope;

    internal SemanticRebuildIntervals(SemanticExecutionPlan plan, SemanticConstraint constraint, SemanticConstraintTarget target)
    {
        _constraint = constraint;
        _declared = target.Interval!;
        _event = plan.Events[target.EventContract];
        _isDate = Primitive(plan, _event, _declared.Start) == SemanticPrimitiveType.Date;
        _hasPersonalLength = _declared.Length?.Property is { } length && IsPersonal(plan, _event, length);
        _scope = [.. target.Properties.Select(property => new ScopeProperty(property, Primitive(plan, _event, property), IsPersonal(plan, _event, property)))];
    }

    enum Reading
    {
        Readable,
        Empty,
        Unreadable
    }

    internal Claim? Read(SemanticFact fact) => ClaimsNothing(fact) ? null : new(IntervalOf(fact), [.. _scope.Select(property => ScopeValue(fact, property))]);

    static Reading ReadDate(SemanticValue? value, bool isDate) => value switch
    {
        SemanticNullValue or SemanticTextValue { Value.Length: 0 } => Reading.Empty,
        _ when Ticks(value, isDate) is { } ticks => ticks == 0 ? Reading.Empty : Reading.Readable,
        _ => Reading.Unreadable
    };

    static Reading ReadLength(SemanticValue? value, bool isPersonal) => value switch
    {
        SemanticNullValue or SemanticNumberValue { Value: 0 } when isPersonal => Reading.Empty,
        _ => AmountFrom(value) is null ? Reading.Unreadable : Reading.Readable
    };

    static Reading ReadScope(SemanticValue? value, SemanticPrimitiveType primitive, bool isPersonal) => value switch
    {
        null => Reading.Unreadable,
        _ when isPersonal && IsEmpty(value, primitive) => Reading.Empty,
        _ => IsReadable(value, primitive) ? Reading.Readable : Reading.Unreadable
    };

    static bool IsEmpty(SemanticValue value, SemanticPrimitiveType primitive) => value switch
    {
        SemanticNullValue or SemanticTextValue { Value.Length: 0 } or SemanticNumberValue { Value: 0 } or SemanticBooleanValue { Value: false } => true,
        SemanticTextValue text when primitive == SemanticPrimitiveType.Uuid => text.Value == Guid.Empty.ToString("D"),
        SemanticTextValue when primitive is SemanticPrimitiveType.Date or SemanticPrimitiveType.DateTime => Ticks(value, primitive == SemanticPrimitiveType.Date) == 0,
        _ => false
    };

    static bool IsReadable(SemanticValue value, SemanticPrimitiveType primitive) => value switch
    {
        SemanticTextValue text => IsReadableText(text.Value, primitive),
        SemanticNumberValue number when primitive == SemanticPrimitiveType.WholeNumber => decimal.Truncate(number.Value) == number.Value,
        SemanticNumberValue => primitive == SemanticPrimitiveType.DecimalNumber,
        SemanticBooleanValue => primitive == SemanticPrimitiveType.Boolean,
        _ => false
    };

    static bool IsReadableText(string text, SemanticPrimitiveType primitive) => primitive switch
    {
        SemanticPrimitiveType.Text => true,
        SemanticPrimitiveType.Uuid => Guid.TryParseExact(text, "D", out var uuid) && uuid.ToString("D", CultureInfo.InvariantCulture) == text,
        SemanticPrimitiveType.Date => TryParseDate(text, out _),
        SemanticPrimitiveType.DateTime => SemanticDateComparisons.TryParseInstant(text, out _),
        SemanticPrimitiveType.Time => TimeOnly.TryParseExact(text, "HH:mm:ss.fffffff", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        _ => false
    };

    static long? Ticks(SemanticIntervalLength length, SemanticFact fact)
    {
        var amount = length.Amount ?? AmountFrom(Value(fact, length.Property!.Value));
        var unit = length.Unit switch
        {
            SemanticClockUnit.Day => TimeSpan.TicksPerDay,
            SemanticClockUnit.Hour => TimeSpan.TicksPerHour,
            _ => TimeSpan.TicksPerMinute
        };

        return checked((long?)amount * unit);
    }

    static decimal? AmountFrom(SemanticValue? value) =>
        value is SemanticNumberValue { Value: > 0 } number && decimal.Truncate(number.Value) == number.Value ? number.Value : null;

    static long? Ticks(SemanticValue? value, bool isDate) => value switch
    {
        SemanticTextValue text when isDate => TryParseDate(text.Value, out var date) ? date.DayNumber * TimeSpan.TicksPerDay : null,
        SemanticTextValue text => SemanticDateComparisons.TryParseInstant(text.Value, out var instant) ? instant.UtcTicks : null,
        _ => null
    };

    static bool TryParseDate(string text, out DateOnly date) => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    static SemanticPrimitiveType Primitive(SemanticExecutionPlan plan, SemanticEventContract @event, SemanticId property)
    {
        var type = TypeOf(@event, property);

        return type.Kind == SemanticTypeReferenceKind.Primitive ? type.Primitive : ConceptOf(plan, type)?.Primitive ?? SemanticPrimitiveType.Unknown;
    }

    static bool IsPersonal(SemanticExecutionPlan plan, SemanticEventContract @event, SemanticId property) =>
        ConceptOf(plan, TypeOf(@event, property))?.Compliance?.Personal is not null;

    static SemanticConcept? ConceptOf(SemanticExecutionPlan plan, SemanticTypeReference type) => type.Kind == SemanticTypeReferenceKind.Concept
        ? plan.Model.Application.Concepts.FirstOrDefault(concept => concept.Id == type.Target)
        : null;

    static SemanticTypeReference TypeOf(SemanticEventContract @event, SemanticId property) =>
        @event.Properties.First(candidate => candidate.Id == property).Type;

    static SemanticValue? Value(SemanticFact fact, SemanticId property) => fact.Values.FirstOrDefault(value => value.TargetProperty == property)?.Value;

    // A recorded fact with an empty date, or an empty personal length or scope value, claims no period, and it still replaces the
    // earlier claim of its event source. A value that is missing or unreadable is no such fact: it is read as a claim, and refused.
    // Two deliberate differences from the reference: the fact being checked follows the same rule, because on rebuild it is already
    // recorded, and so does an empty personal scope value, because two accepted bookings with different scopes can have the same
    // empty scope when read back, and that must not refuse a valid history.
    bool ClaimsNothing(SemanticFact fact)
    {
        var readings = Readings(fact).ToArray();

        return readings.Contains(Reading.Empty) && !readings.Contains(Reading.Unreadable);
    }

    IEnumerable<Reading> Readings(SemanticFact fact)
    {
        yield return ReadDate(Value(fact, _declared.Start), _isDate);
        if (_declared.End is { } end)
        {
            yield return ReadDate(Value(fact, end), _isDate);
        }

        if (_declared.Length?.Property is { } length)
        {
            yield return ReadLength(Value(fact, length), _hasPersonalLength);
        }

        foreach (var property in _scope)
        {
            yield return ReadScope(Value(fact, property.Id), property.Primitive, property.IsPersonal);
        }
    }

    SemanticValue ScopeValue(SemanticFact fact, ScopeProperty property)
    {
        var value = Value(fact, property.Id);
        if (value is null || !IsReadable(value, property.Primitive))
        {
            throw Unreadable();
        }

        return _constraint.IgnoreCasing && property.Primitive == SemanticPrimitiveType.Text && value is SemanticTextValue text
            ? new SemanticTextValue(text.Value.ToLowerInvariant())
            : value;
    }

    Interval IntervalOf(SemanticFact fact)
    {
        try
        {
            return ReadInterval(fact) ?? throw Unreadable();
        }
        catch (OverflowException)
        {
            throw Unreadable();
        }
    }

    Interval? ReadInterval(SemanticFact fact)
    {
        var start = Ticks(Value(fact, _declared.Start), _isDate);
        var end = _declared.End is { } property
            ? Ticks(Value(fact, property), _isDate)
            : checked(start + Ticks(_declared.Length!, fact));
        var guardedStart = checked(start - Buffer(_constraint.Buffer?.Before));
        var guardedEnd = checked(end + Buffer(_constraint.Buffer?.After));

        return (start, end, guardedStart, guardedEnd) is ({ } from, { } to, { } guardedFrom, { } guardedTo) &&
            from < to && guardedFrom >= 0 && guardedTo <= DateTime.MaxValue.Ticks
                ? new(from, to, guardedFrom, guardedTo)
                : null;

        long? Buffer(SemanticIntervalLength? length) => length is null ? 0 : Ticks(length, fact);
    }

    SemanticWorldRebuildRefused Unreadable() => new($"Constraint '{_constraint.Name}' cannot read a valid interval from '{_event.Name}'.");

    // Both ends are half-open. A buffer keeps the other interval's core out, never its buffer, so two buffers do not add up.
    [StructLayout(LayoutKind.Auto)]
    internal readonly record struct Interval(long Start, long End, long GuardedStart, long GuardedEnd)
    {
        internal bool Conflicts(Interval other) =>
            (GuardedStart < other.End && other.Start < GuardedEnd) ||
            (other.GuardedStart < End && Start < other.GuardedEnd);
    }

    [StructLayout(LayoutKind.Auto)]
    internal readonly record struct Claim(Interval Interval, ImmutableArray<SemanticValue> Scope);

    [StructLayout(LayoutKind.Auto)]
    readonly record struct ScopeProperty(SemanticId Id, SemanticPrimitiveType Primitive, bool IsPersonal);
}
