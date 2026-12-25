// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Defines the scalar command clock contract shared by rendering and execution.</summary>
internal static class SemanticCommandClockSupport
{
    internal const string BuiltInContextMember = "timeZone";

    internal const string OffsetOutsideRange = "The command clock offset is outside the supported date or instant range.";

    internal static bool Uses(SemanticCommand command) => command.Calendar is not null || command.Validations.Any(rule => rule.ClockOperand is not null) || Conditions(command).Any(Uses) || UsesMapping(command);

    internal static bool UsesMapping(SemanticCommand command) => MappingSources(command).Any();

    internal static bool UsesValueOffset(SemanticCommand command) => command.Validations.Any(rule => rule.ClockOperand?.AmountFrom is not null) ||
        Conditions(command).Any(UsesValueOffset);

    internal static bool UsesValueOffset(SemanticCondition condition) => ClockOperands(condition).Any(clock => clock.AmountFrom is not null);

    internal static bool Uses(SemanticCondition condition) => condition switch
    {
        SemanticLogicalCondition logical => Uses(logical.Left) || Uses(logical.Right),
        SemanticComparison comparison => Uses(comparison.Left) || Uses(comparison.Right),
        _ => false
    };

    internal static bool FixedCalendar(SemanticApplication application) =>
        application.ContextMembers.IsEmpty && (application.TimeZone is null || (!application.TimeZone.Configurable && Iana(application.TimeZone.Id)));

    internal static bool RuntimeCalendar(SemanticApplication application) => application.TimeZone is null || Iana(application.TimeZone.Id);

    internal static bool RenderableCalendar(SemanticApplication application) => RuntimeCalendar(application) && application.TimeZone is not { Configurable: true };

    internal static bool Supports(SemanticApplication application, SemanticCommand command) =>
        (ContextMember(command) is not null || RenderableCalendar(application)) && SupportsAtRuntime(application, command);

    internal static bool SupportsAtRuntime(SemanticApplication application, SemanticCommand command) =>
        RuntimeCalendar(application) && RuntimeCommandCalendar(application, command) && CommandRules(application, command);

    internal static string? ContextMember(SemanticCommand command) => command.Calendar is { TimeZone: null } calendar
        ? calendar.ContextMember ?? BuiltInContextMember
        : null;

    internal static string FixedZone(SemanticApplication application, SemanticCommand command) =>
        command.Calendar?.TimeZone ?? ApplicationZone(application);

    internal static (string? Zone, string? Failure) RuntimeZone(SemanticApplication application, SemanticCommand command, string? suppliedZone)
    {
        if (ContextMember(command) is not { } member)
        {
            return (command.Calendar?.TimeZone ?? suppliedZone ?? ApplicationZone(application), null);
        }
        return ContextZone($"Command '{command.Name}'", member, suppliedZone);
    }

    internal static (string? Zone, string? Failure) ContextZone(string operation, string member, string? suppliedZone)
    {
        if (string.IsNullOrWhiteSpace(suppliedZone))
        {
            return (null, $"{operation} reads its calendar from $context.{member}, and the execution request supplies none.");
        }
        return Iana(suppliedZone) ? (suppliedZone, null) : (null, $"The calendar time zone '{suppliedZone}' is not a known IANA time zone.");
    }

    internal static bool Validation(SemanticValidationRule rule, IReadOnlyList<SemanticProperty> properties, SemanticApplication application)
    {
        if (rule.ClockOperand is null) return true;
        var property = properties.FirstOrDefault(property => property.Id == rule.Property && !property.IsGenerated);
        var clockType = ClockType(rule.ClockOperand, properties, application);
        return clockType is not null && Ordered(rule.Kind) && rule.Operand is null && property is not null && Primitive(property.Type, application) == clockType;
    }

    internal static bool Supports(SemanticCondition condition, IReadOnlyList<SemanticProperty> properties, SemanticApplication application, Func<string, SemanticId, SemanticProperty?>? readProperty = null) => condition switch
    {
        SemanticLogicalCondition logical => Enum.IsDefined(logical.Operator) &&
            Supports(logical.Left, properties, application, readProperty) && Supports(logical.Right, properties, application, readProperty),
        SemanticComparison comparison => !Uses(comparison) || Comparison(comparison, properties, application, readProperty),
        _ => false
    };

    internal static bool Comparison(SemanticComparison comparison, IReadOnlyList<SemanticProperty> properties, SemanticApplication application, Func<string, SemanticId, SemanticProperty?>? readProperty = null)
    {
        if (!Ordered(comparison.Operator)) return false;
        if (comparison.Left.Clock is not null && comparison.Right.Clock is not null) return false;
        var left = OperandType(comparison.Left, properties, application, readProperty);
        return left is not null && left == OperandType(comparison.Right, properties, application, readProperty);
    }

    internal static bool Mapping(SemanticClockExpression expression, SemanticTypeReference target, SemanticApplication application) =>
        expression.Type == target && ClockType(expression.Operand) is { } primitive && Primitive(target, application) == primitive;

    internal static bool Iana(string? id) => !string.IsNullOrWhiteSpace(id) &&
        TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) && (id == "UTC" || zone.HasIanaId);

    internal static bool OffsetFits(SemanticClockOperand clock, DateTimeOffset instant, TimeZoneInfo zone)
    {
        if (!OffsetFits(clock)) return false;
        if (clock.Amount == 0) return true;
        if (clock.Kind == SemanticClockKind.Today)
        {
            var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);
            var day = date.DayNumber + clock.Amount;
            return day >= DateOnly.MinValue.DayNumber && day <= DateOnly.MaxValue.DayNumber;
        }

        var shift = clock.Amount * TicksPerUnit(clock.Unit);
        return InstantFits(instant.Ticks + shift) && InstantFits(instant.UtcTicks + shift);
    }

    internal static bool OffsetOverflows(SemanticCommand command, DateTimeOffset instant, string? zoneId)
    {
        if (zoneId is null || !TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone)) return false;
        return command.Validations.Select(rule => rule.ClockOperand).OfType<SemanticClockOperand>()
            .Concat(Conditions(command).SelectMany(ClockOperands))
            .Concat(MappingSources(command).Select(clock => clock.Operand))
            .Any(clock => clock.AmountFrom is null && clock.Amount != 0 && !OffsetFits(clock, instant, zone));
    }

    internal static HashSet<SemanticId> CommandAmountProperties(SemanticCommand command) => [.. command.Validations.Select(rule => rule.ClockOperand).OfType<SemanticClockOperand>()
        .Concat(Conditions(command).SelectMany(ClockOperands)).Select(clock => clock.AmountFrom)
        .OfType<SemanticClockAmountReference>().Where(amount => amount.Read is null).Select(amount => amount.Property)];

    internal static long TicksPerUnit(SemanticClockUnit unit) => unit switch
    {
        SemanticClockUnit.Day => TimeSpan.TicksPerDay,
        SemanticClockUnit.Hour => TimeSpan.TicksPerHour,
        SemanticClockUnit.Minute => TimeSpan.TicksPerMinute,
        _ => 0
    };

    static bool CommandRules(SemanticApplication application, SemanticCommand command) =>
        command.Validations.All(rule => Validation(rule, command.Properties, application)) &&
        command.Requirements.All(requirement => Supports(requirement.Condition, command.Properties, application, (read, property) => ReadProperty(application, command, read, property))) &&
        command.Produces.All(produced => produced.When is null || Supports(produced.When, command.Properties, application)) &&
        Mappings(application, command);

    static SemanticProperty? ReadProperty(SemanticApplication application, SemanticCommand command, string alias, SemanticId property)
    {
        if (command.Reads.FirstOrDefault(read => read.Name == alias) is not { } read) return null;
        return GeneratedTypeNames.AllSlices(application).SelectMany(location => location.Slice.ReadModels)
            .FirstOrDefault(view => view.Id == read.ReadModel)?.Properties.FirstOrDefault(candidate => candidate.Id == property);
    }

    static IEnumerable<SemanticClockExpression> MappingSources(SemanticCommand command) =>
        command.Produces.SelectMany(produced => produced.Mappings).Select(mapping => mapping.Source).OfType<SemanticClockExpression>();

    static bool Mappings(SemanticApplication application, SemanticCommand command) =>
        !UsesMapping(command) || command.Produces.All(produced => Mappings(application, produced));

    static bool Mappings(SemanticApplication application, SemanticProducedEvent produced)
    {
        var mappings = produced.Mappings.Where(mapping => mapping.Source is SemanticClockExpression).ToArray();
        if (mappings.Length == 0) return true;
        var contract = GeneratedTypeNames.AllSlices(application).SelectMany(location => location.Slice.Events).FirstOrDefault(candidate => candidate.Id == produced.EventContract);
        return contract is not null && mappings.All(mapping => contract.Properties.FirstOrDefault(property => property.Id == mapping.TargetProperty) is { } target &&
            Mapping((SemanticClockExpression)mapping.Source, target.Type, application));
    }

    static string ApplicationZone(SemanticApplication application) => application.TimeZone?.Id ?? "UTC";

    static bool FixedCommandCalendar(SemanticCommand command) => command.Calendar is null ||
        (command.Calendar.ContextMember is null && Iana(command.Calendar.TimeZone));

    static bool RuntimeCommandCalendar(SemanticApplication application, SemanticCommand command) => ContextMember(command) is { } member
        ? member == BuiltInContextMember || application.ContextMembers.Contains(member, StringComparer.Ordinal)
        : FixedCommandCalendar(command);

    static IEnumerable<SemanticCondition> Conditions(SemanticCommand command) =>
        command.Requirements.Select(requirement => requirement.Condition)
            .Concat(command.Produces.Select(produced => produced.When).OfType<SemanticCondition>());

    static bool Uses(SemanticConditionOperand operand) => operand.Clock is not null || operand.DateOf;

    static IEnumerable<SemanticClockOperand> ClockOperands(SemanticCondition condition) => condition switch
    {
        SemanticLogicalCondition logical => ClockOperands(logical.Left).Concat(ClockOperands(logical.Right)),
        SemanticComparison comparison => new[] { comparison.Left.Clock, comparison.Right.Clock }.OfType<SemanticClockOperand>(),
        _ => []
    };

    static SemanticPrimitiveType? ClockType(SemanticClockOperand clock, IReadOnlyList<SemanticProperty>? properties = null, SemanticApplication? application = null, Func<string, SemanticId, SemanticProperty?>? readProperty = null)
    {
        var valid = clock.AmountFrom is { } amount
            ? properties is not null && application is not null && clock.Amount is 1 or -1 && TicksPerUnit(clock.Unit) > 0 &&
                NumericAmount(amount, properties, application, readProperty)
            : OffsetFits(clock);
        if (!valid) return null;
        return clock switch
        {
            { Kind: SemanticClockKind.Today, Unit: SemanticClockUnit.Day, DateOf: false } => SemanticPrimitiveType.Date,
            { Kind: SemanticClockKind.Now } => clock.DateOf ? SemanticPrimitiveType.Date : SemanticPrimitiveType.DateTime,
            _ => null
        };
    }

    static bool NumericAmount(SemanticClockAmountReference amount, IReadOnlyList<SemanticProperty> properties, SemanticApplication application, Func<string, SemanticId, SemanticProperty?>? readProperty)
    {
        var property = amount.Read is { } read ? readProperty?.Invoke(read, amount.Property) : properties.FirstOrDefault(candidate => candidate.Id == amount.Property);
        if (property is not { IsGenerated: false, Type: { IsCollection: false, IsOptional: false } type }) return false;
        var primitive = type.Kind == SemanticTypeReferenceKind.Primitive ? type.Primitive : Concept(type, application);
        return primitive is SemanticPrimitiveType.WholeNumber or SemanticPrimitiveType.DecimalNumber;
    }

    static bool OffsetFits(SemanticClockOperand clock)
    {
        var ticks = TicksPerUnit(clock.Unit);
        return clock.AmountFrom is null && ticks > 0 && Math.Abs((long)clock.Amount) <= DateTime.MaxValue.Ticks / ticks;
    }

    static bool InstantFits(long ticks) => ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks;

    static SemanticPrimitiveType? OperandType(SemanticConditionOperand operand, IReadOnlyList<SemanticProperty> properties, SemanticApplication application, Func<string, SemanticId, SemanticProperty?>? readProperty)
    {
        if (!CommandOperand(operand)) return null;
        if (operand.Clock is { } clock) return operand.DateOf ? null : ClockType(clock, properties, application, readProperty);
        var type = properties.FirstOrDefault(property => property.Id == operand.Property && !property.IsGenerated)?.Type;
        if (type is null or { IsOptional: true }) return null;
        var primitive = Primitive(type, application);
        return operand.DateOf ? ProjectedType(primitive) : primitive;
    }

    static bool CommandOperand(SemanticConditionOperand operand) => operand.Read is null && !operand.CallerId && !operand.CallerUserName && operand.Value is null;

    static SemanticPrimitiveType? ProjectedType(SemanticPrimitiveType? primitive) =>
        primitive == SemanticPrimitiveType.DateTime ? SemanticPrimitiveType.Date : null;

    static SemanticPrimitiveType? Primitive(SemanticTypeReference type, SemanticApplication application)
    {
        if (type.IsCollection) return null;
        var primitive = type.Kind == SemanticTypeReferenceKind.Primitive ? type.Primitive : Concept(type, application);
        return primitive is SemanticPrimitiveType.Date or SemanticPrimitiveType.DateTime ? primitive : null;
    }

    static SemanticPrimitiveType? Concept(SemanticTypeReference type, SemanticApplication application) => type.Kind == SemanticTypeReferenceKind.Concept
        ? application.Concepts.FirstOrDefault(concept => concept.Id == type.Target && concept.Values.IsEmpty && concept.Compliance is null)?.Primitive
        : null;

    static bool Ordered(SemanticValidationRuleKind kind) => kind is
        SemanticValidationRuleKind.Equal or SemanticValidationRuleKind.NotEqual or
        SemanticValidationRuleKind.LessThan or SemanticValidationRuleKind.LessThanOrEqual or
        SemanticValidationRuleKind.GreaterThan or SemanticValidationRuleKind.GreaterThanOrEqual;

    static bool Ordered(SemanticComparisonOperator operation) => operation is
        SemanticComparisonOperator.Equal or SemanticComparisonOperator.NotEqual or
        SemanticComparisonOperator.LessThan or SemanticComparisonOperator.LessThanOrEqual or
        SemanticComparisonOperator.GreaterThan or SemanticComparisonOperator.GreaterThanOrEqual;
}
