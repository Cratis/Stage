// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Defines the fixed-calendar, scalar command clock contract shared by rendering and execution.</summary>
internal static class SemanticCommandClockSupport
{
    internal static bool Uses(SemanticCommand command) => command.Calendar is not null || command.Validations.Any(rule => rule.ClockOperand is not null) || Conditions(command).Any(Uses);

    internal static bool Uses(SemanticCondition condition) => condition switch
    {
        SemanticLogicalCondition logical => Uses(logical.Left) || Uses(logical.Right),
        SemanticComparison comparison => Uses(comparison.Left) || Uses(comparison.Right),
        _ => false
    };

    internal static bool FixedCalendar(SemanticApplication application) =>
        application.ContextMembers.IsEmpty && (application.TimeZone is null || (!application.TimeZone.Configurable && Iana(application.TimeZone.Id)));

    internal static bool Supports(SemanticApplication application, SemanticCommand command) =>
        FixedCalendar(application) && Calendar(command) &&
        command.Validations.All(rule => Validation(rule, command.Properties, application)) &&
        Conditions(command).All(condition => Supports(condition, command.Properties, application));

    internal static bool Validation(SemanticValidationRule rule, IReadOnlyList<SemanticProperty> properties, SemanticApplication application)
    {
        if (rule.ClockOperand is null) return true;
        var property = properties.FirstOrDefault(property => property.Id == rule.Property && !property.IsGenerated);
        var clockType = ClockType(rule.ClockOperand);
        return clockType is not null && Ordered(rule.Kind) && rule.Operand is null && property is not null && Primitive(property.Type, application) == clockType;
    }

    internal static bool Supports(SemanticCondition condition, IReadOnlyList<SemanticProperty> properties, SemanticApplication application) => condition switch
    {
        SemanticLogicalCondition logical => Enum.IsDefined(logical.Operator) &&
            Supports(logical.Left, properties, application) && Supports(logical.Right, properties, application),
        SemanticComparison comparison => !Uses(comparison) || Comparison(comparison, properties, application),
        _ => false
    };

    internal static bool Comparison(SemanticComparison comparison, IReadOnlyList<SemanticProperty> properties, SemanticApplication application)
    {
        if (!Ordered(comparison.Operator)) return false;
        if (comparison.Left.Clock is not null && comparison.Right.Clock is not null) return false;
        var left = OperandType(comparison.Left, properties, application);
        return left is not null && left == OperandType(comparison.Right, properties, application);
    }

    internal static bool Iana(string? id) => !string.IsNullOrWhiteSpace(id) &&
        TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) && (id == "UTC" || zone.HasIanaId);

    static bool Calendar(SemanticCommand command) => command.Calendar is null ||
        (command.Calendar.ContextMember is null && Iana(command.Calendar.TimeZone));

    static IEnumerable<SemanticCondition> Conditions(SemanticCommand command) =>
        command.Requirements.Select(requirement => requirement.Condition)
            .Concat(command.Produces.Select(produced => produced.When).OfType<SemanticCondition>());

    static bool Uses(SemanticConditionOperand operand) => operand.Clock is not null || operand.DateOf;

    static SemanticPrimitiveType? ClockType(SemanticClockOperand clock) => clock switch
    {
        { Kind: SemanticClockKind.Today, Unit: SemanticClockUnit.Day, DateOf: false } => SemanticPrimitiveType.Date,
        { Kind: SemanticClockKind.Now } when Enum.IsDefined(clock.Unit) => clock.DateOf ? SemanticPrimitiveType.Date : SemanticPrimitiveType.DateTime,
        _ => null
    };

    static SemanticPrimitiveType? OperandType(SemanticConditionOperand operand, IReadOnlyList<SemanticProperty> properties, SemanticApplication application)
    {
        if (!CommandOperand(operand)) return null;
        if (operand.Clock is { } clock) return operand.DateOf ? null : ClockType(clock);
        var type = properties.FirstOrDefault(property => property.Id == operand.Property && !property.IsGenerated)?.Type;
        if (type is null or { IsOptional: true }) return null;
        var primitive = Primitive(type, application);
        return operand.DateOf ? ProjectedType(primitive) : primitive;
    }

    static bool CommandOperand(SemanticConditionOperand operand) => operand.Read is null && !operand.CallerId && operand.Value is null;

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
