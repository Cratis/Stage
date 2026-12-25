// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Host;

// Mirrors the reference's append-order interval check, which is internal. A fact whose scope or interval
// cannot be read refuses the rebuild; no message carries a stored value.
internal static class SemanticRebuildIntervals
{
    enum Reading
    {
        Readable,
        Empty,
        Unreadable
    }

    internal static bool Violates(SemanticExecutionPlan plan, SemanticConstraint constraint, SemanticFact candidate, IEnumerable<SemanticFact> history)
    {
        var target = Target(constraint, candidate.EventContract)!;
        if (ClaimsNothing(plan, target, candidate))
        {
            return false;
        }

        var interval = IntervalOf(plan, constraint, target, candidate);
        var scope = ScopeOf(plan, constraint, target, candidate);

        return ActiveClaims(constraint, candidate, history).Any(claim =>
            !ClaimsNothing(plan, claim.Target, claim.Fact) &&
            scope.SequenceEqual(ScopeOf(plan, constraint, claim.Target, claim.Fact)) &&
            interval.Conflicts(IntervalOf(plan, constraint, claim.Target, claim.Fact)));
    }

    // Only the last claim or release of each other event source counts; superseded facts are not read.
    static Dictionary<SemanticValue, (SemanticFact Fact, SemanticConstraintTarget Target)>.ValueCollection ActiveClaims(
        SemanticConstraint constraint, SemanticFact candidate, IEnumerable<SemanticFact> history)
    {
        var claims = new Dictionary<SemanticValue, (SemanticFact Fact, SemanticConstraintTarget Target)>();
        foreach (var fact in history.Where(fact => fact.Destination != candidate.Destination))
        {
            if (constraint.ReleasedBy.Contains(fact.EventContract))
            {
                claims.Remove(fact.Destination);
            }
            else if (Target(constraint, fact.EventContract) is { } target)
            {
                claims[fact.Destination] = (fact, target);
            }
        }

        return claims.Values;
    }

    // A recorded fact with an empty date, or an empty personal length or scope value, claims no period, and it still replaces the
    // earlier claim of its event source. A value that is missing or unreadable is no such fact: it is read as a claim, and refused.
    // Two deliberate differences from the reference: the fact being checked follows the same rule, because on rebuild it is already
    // recorded, and so does an empty personal scope value, because two accepted bookings with different scopes can have the same
    // empty scope when read back, and that must not refuse a valid history.
    static bool ClaimsNothing(SemanticExecutionPlan plan, SemanticConstraintTarget target, SemanticFact fact)
    {
        var readings = Readings(plan, target, fact).ToArray();

        return readings.Contains(Reading.Empty) && !readings.Contains(Reading.Unreadable);
    }

    static IEnumerable<Reading> Readings(SemanticExecutionPlan plan, SemanticConstraintTarget target, SemanticFact fact)
    {
        var interval = target.Interval!;
        var isDate = Primitive(plan, fact, interval.Start) == SemanticPrimitiveType.Date;
        yield return ReadDate(Value(fact, interval.Start), isDate);
        if (interval.End is { } end)
        {
            yield return ReadDate(Value(fact, end), isDate);
        }

        if (interval.Length?.Property is { } length)
        {
            yield return ReadLength(Value(fact, length), IsPersonal(plan, fact, length));
        }

        foreach (var property in target.Properties)
        {
            yield return ReadScope(Value(fact, property), Primitive(plan, fact, property), IsPersonal(plan, fact, property));
        }
    }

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

    static ImmutableArray<SemanticValue> ScopeOf(SemanticExecutionPlan plan, SemanticConstraint constraint, SemanticConstraintTarget target, SemanticFact fact) =>
        [.. target.Properties.Select(property => ScopeValue(plan, constraint, fact, property))];

    static SemanticValue ScopeValue(SemanticExecutionPlan plan, SemanticConstraint constraint, SemanticFact fact, SemanticId property)
    {
        var primitive = Primitive(plan, fact, property);
        var value = Value(fact, property);
        if (value is null || !IsReadable(value, primitive))
        {
            throw Unreadable(plan, constraint, fact);
        }

        return constraint.IgnoreCasing && primitive == SemanticPrimitiveType.Text && value is SemanticTextValue text
            ? new SemanticTextValue(text.Value.ToLowerInvariant())
            : value;
    }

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

    static Interval IntervalOf(SemanticExecutionPlan plan, SemanticConstraint constraint, SemanticConstraintTarget target, SemanticFact fact)
    {
        try
        {
            return ReadInterval(plan, constraint, target.Interval!, fact) ?? throw Unreadable(plan, constraint, fact);
        }
        catch (OverflowException)
        {
            throw Unreadable(plan, constraint, fact);
        }
    }

    static Interval? ReadInterval(SemanticExecutionPlan plan, SemanticConstraint constraint, SemanticConstraintInterval declared, SemanticFact fact)
    {
        var isDate = Primitive(plan, fact, declared.Start) == SemanticPrimitiveType.Date;
        var start = Ticks(Value(fact, declared.Start), isDate);
        var end = declared.End is { } property
            ? Ticks(Value(fact, property), isDate)
            : checked(start + Ticks(declared.Length!, fact));
        var guardedStart = checked(start - Buffer(constraint.Buffer?.Before));
        var guardedEnd = checked(end + Buffer(constraint.Buffer?.After));

        return (start, end, guardedStart, guardedEnd) is ({ } from, { } to, { } guardedFrom, { } guardedTo) &&
            from < to && guardedFrom >= 0 && guardedTo <= DateTime.MaxValue.Ticks
                ? new(from, to, guardedFrom, guardedTo)
                : null;

        long? Buffer(SemanticIntervalLength? length) => length is null ? 0 : Ticks(length, fact);
    }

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

    static SemanticPrimitiveType Primitive(SemanticExecutionPlan plan, SemanticFact fact, SemanticId property)
    {
        var type = TypeOf(plan, fact, property);

        return type.Kind == SemanticTypeReferenceKind.Primitive ? type.Primitive : ConceptOf(plan, type)?.Primitive ?? SemanticPrimitiveType.Unknown;
    }

    static bool IsPersonal(SemanticExecutionPlan plan, SemanticFact fact, SemanticId property) =>
        ConceptOf(plan, TypeOf(plan, fact, property))?.Compliance?.Personal is not null;

    static SemanticConcept? ConceptOf(SemanticExecutionPlan plan, SemanticTypeReference type) => type.Kind == SemanticTypeReferenceKind.Concept
        ? plan.Model.Application.Concepts.FirstOrDefault(concept => concept.Id == type.Target)
        : null;

    static SemanticTypeReference TypeOf(SemanticExecutionPlan plan, SemanticFact fact, SemanticId property) =>
        plan.Events[fact.EventContract].Properties.First(candidate => candidate.Id == property).Type;

    static SemanticValue? Value(SemanticFact fact, SemanticId property) => fact.Values.FirstOrDefault(value => value.TargetProperty == property)?.Value;

    static SemanticConstraintTarget? Target(SemanticConstraint constraint, SemanticId id) => constraint.Targets.FirstOrDefault(target => target.EventContract == id);

    static SemanticWorldRebuildRefused Unreadable(SemanticExecutionPlan plan, SemanticConstraint constraint, SemanticFact fact) =>
        new($"Constraint '{constraint.Name}' cannot read a valid interval from '{plan.Events[fact.EventContract].Name}'.");

    // Both ends are half-open. A buffer keeps the other interval's core out, never its buffer, so two buffers do not add up.
    [StructLayout(LayoutKind.Auto)]
    readonly record struct Interval(long Start, long End, long GuardedStart, long GuardedEnd)
    {
        internal bool Conflicts(Interval other) =>
            (GuardedStart < other.End && other.Start < GuardedEnd) ||
            (other.GuardedStart < End && Start < other.GuardedEnd);
    }
}
