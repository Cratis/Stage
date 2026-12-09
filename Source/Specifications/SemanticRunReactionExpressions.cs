// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Specifications.Commands;
using Cratis.Stage.Specifications.Comparison;

namespace Cratis.Stage.Specifications;

internal static class SemanticRunReactionExpressions
{
    // "O" plus ISO 8601 with Z or an offset and no or 1-7 fractional digits; a value without an offset keeps matching "O" as before.
    static readonly string[] _dateTimeFormats = ["O", "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"];

    static readonly Dictionary<SemanticComparisonOperator, Func<decimal, decimal, bool>> _orderings = new()
    {
        [SemanticComparisonOperator.GreaterThan] = (left, right) => left > right,
        [SemanticComparisonOperator.GreaterThanOrEqual] = (left, right) => left >= right,
        [SemanticComparisonOperator.LessThan] = (left, right) => left < right,
        [SemanticComparisonOperator.LessThanOrEqual] = (left, right) => left <= right
    };

    internal static SemanticValue EvaluateProduction(SemanticExpression expression, SemanticReactionCause cause, SemanticInvocationRefusalOutcome? refusal) =>
        expression is SemanticInvocationValueExpression member
            ? EvaluateAbilityValue(member, cause.AbilityAnswer)
            : Evaluate(expression, cause.Values, refusal, cause.Occurred, cause.Destination);

    internal static SemanticValue EvaluateDestination(SemanticExpression expression, SemanticReactionCause cause) =>
        expression is SemanticInvocationValueExpression member
            ? EvaluateAbilityValue(member, cause.AbilityAnswer)
            : Evaluate(expression, cause.Values, eventSource: cause.Destination);

    internal static SemanticValue Evaluate(SemanticExpression expression, IReadOnlyDictionary<SemanticId, SemanticValue> values, SemanticInvocationRefusalOutcome? refusal = null, DateTimeOffset? occurred = null, SemanticValue? eventSource = null) => expression switch
    {
        SemanticEventContextExpression { Value: SemanticEventContextValueKind.EventSourceIdentity } when eventSource is { } and not SemanticNullValue => eventSource,
        SemanticEventContextExpression { Value: SemanticEventContextValueKind.Occurred } when occurred is { } instant => SemanticValue.Text(instant.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)),
        SemanticRefusalExpression member when refusal is not null => refusal.ValueOf(member.Member),
        SemanticValueExpression literal => literal.Value,
        SemanticResolvedExpression { Root: SemanticExpressionRootKind.Event or SemanticExpressionRootKind.Trigger, Source: SemanticExpressionSourceKind.Property } property when values.TryGetValue(property.Target, out var value) => value,
        _ => throw new InvalidSemanticContract("An execution expression is unresolved in its declared root scope.")
    };

    internal static bool Matches(SemanticCondition condition, IReadOnlyDictionary<SemanticId, SemanticValue> values) => condition switch
    {
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.And } logical => Matches(logical.Left, values) && Matches(logical.Right, values),
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.Or } logical => Matches(logical.Left, values) || Matches(logical.Right, values),
        SemanticComparison comparison => Compare(comparison, values),
        _ => throw new InvalidSemanticContract("Unknown condition node or operator.")
    };

    internal static void Validate(SemanticExecutionPlan plan, SemanticValue value, SemanticTypeReference type, string description) =>
        Validate(plan, value, type, description, 0, false);

    // A property value explains a mismatch with the expected type, like the evaluator does for a command property.
    internal static void ValidateProperty(SemanticExecutionPlan plan, SemanticValue value, SemanticTypeReference type, string description) =>
        Validate(plan, value, type, description, 0, true);

    static void Validate(SemanticExecutionPlan plan, SemanticValue value, SemanticTypeReference type, string description, int depth, bool explain)
    {
        if (depth >= 64) throw new InvalidSemanticContract("A semantic value exceeds the canonical maximum depth of 64.");
        if (value is SemanticNullValue)
        {
            if (type.IsOptional) return;
            throw explain && IsScalar(type)
                ? SemanticRunPropertyMismatch.Create(description, value, UnderlyingPrimitive(plan, type), ConceptOf(plan, type))
                : new InvalidSemanticContract($"A null {description} is incompatible with a required target.");
        }
        if (type.IsCollection)
        {
            if (value is not SemanticArrayValue array) throw new InvalidSemanticContract($"A {description} is incompatible with its collection target type.");
            foreach (var member in array.Values)
                Validate(plan, member, type with { IsCollection = false, IsOptional = false }, $"element of {description}", depth + 1, explain);
            return;
        }
        if (type.Kind == SemanticTypeReferenceKind.CompositeType)
        {
            ValidateObject(plan, value, type, description, depth, explain);
            return;
        }
        var concept = ConceptOf(plan, type);
        var primitive = concept?.Primitive ?? type.Primitive;

        // A malformed DateTime keeps the runner's own message: it accepts one to seven fractional digits, unlike the evaluator's hint.
        if (!IsCompatible(value, primitive)) throw explain && primitive != SemanticPrimitiveType.DateTime ? SemanticRunPropertyMismatch.Create(description, value, primitive, concept) : new InvalidSemanticContract(IncompatibleMessage(description, primitive, value));
        if (!IsDeclaredValue(concept, value)) throw explain ? SemanticRunPropertyMismatch.Create(description, value, primitive, concept) : new InvalidSemanticContract($"A {description} targets an enumeration concept but is not a declared value.");
    }

    static SemanticValue EvaluateAbilityValue(SemanticInvocationValueExpression expression, SemanticAbilityAnswer? answer)
    {
        var value = (expression.Source, answer) switch
        {
            ("result", { Kind: SemanticAbilityAnswerKind.Returned } returned) => returned.Values.FirstOrDefault(field =>
                string.Equals(field.Name, expression.Member, StringComparison.Ordinal))?.Value,
            ("outcome", { Kind: SemanticAbilityAnswerKind.Outcome, Outcome: { } outcome }) => SemanticValue.Text(outcome),
            ("failure", { Kind: SemanticAbilityAnswerKind.Failed, Reason: { } reason }) => SemanticValue.Text(reason),
            _ => null
        };
        return value ?? throw new MissingReactionAbilityAnswer($"The reaction reads '${expression.Source}{(expression.Member.Length == 0 ? string.Empty : "." + expression.Member)}' of an ability, which the specification gives no answer for ('given <System>.<Ability> returns|answers|fails').");
    }

    static void ValidateObject(SemanticExecutionPlan plan, SemanticValue value, SemanticTypeReference type, string description, int depth, bool explain)
    {
        var definition = plan.Model.Application.Types.SingleOrDefault(candidate => candidate.Id == type.Target);
        if (value is not SemanticCompositeValue composite || definition is null)
        {
            throw new InvalidSemanticContract($"A {description} is incompatible with its composite target type.");
        }
        var declared = definition.Properties.ToDictionary(property => property.Id);
        var assigned = new HashSet<SemanticId>();
        foreach (var member in composite.Properties)
        {
            if (!assigned.Add(member.TargetProperty)) throw new InvalidSemanticContract($"Composite value property '{member.TargetProperty}' is duplicated.");
            if (!declared.TryGetValue(member.TargetProperty, out var property)) throw new InvalidSemanticContract($"Composite value property '{member.TargetProperty}' is unknown for '{definition.Name}'.");
            Validate(plan, member.Value, property.Type, $"property '{property.Name}' of {description}", depth + 1, explain);
        }
        if (definition.Properties.Any(property => !property.Type.IsOptional && !assigned.Contains(property.Id)))
        {
            throw new InvalidSemanticContract($"A {description} is missing one or more required properties of '{definition.Name}'.");
        }
    }

    static bool IsScalar(SemanticTypeReference type) => !type.IsCollection && type.Kind is SemanticTypeReferenceKind.Primitive or SemanticTypeReferenceKind.Concept;

    static SemanticPrimitiveType UnderlyingPrimitive(SemanticExecutionPlan plan, SemanticTypeReference type) => ConceptOf(plan, type)?.Primitive ?? type.Primitive;

    static SemanticConcept? ConceptOf(SemanticExecutionPlan plan, SemanticTypeReference type) =>
        type.Kind == SemanticTypeReferenceKind.Concept ? plan.Model.Application.Concepts.Single(concept => concept.Id == type.Target) : null;

    // Never interpolate the submitted value: a property can be marked secret.
    static string IncompatibleMessage(string description, SemanticPrimitiveType primitive, SemanticValue value) =>
        primitive == SemanticPrimitiveType.DateTime && value is SemanticTextValue
            ? $"A {description} expects an ISO 8601 date and time such as 2031-03-10T10:00:00Z."
            : $"A {description} is incompatible with its target type.";

    static bool IsCompatible(SemanticValue value, SemanticPrimitiveType primitive) => value switch
    {
        SemanticTextValue text => TextMatches(text.Value, primitive),
        SemanticNumberValue number => primitive == SemanticPrimitiveType.DecimalNumber || (primitive == SemanticPrimitiveType.WholeNumber && decimal.Truncate(number.Value) == number.Value),
        SemanticBooleanValue => primitive == SemanticPrimitiveType.Boolean,
        _ => false
    };

    static bool IsDeclaredValue(SemanticConcept? concept, SemanticValue value) =>
        concept is not { Values.IsEmpty: false } || (value is SemanticTextValue enumerated && concept.Values.Contains(enumerated.Value, StringComparer.Ordinal));

    static bool TextMatches(string value, SemanticPrimitiveType primitive) => primitive switch
    {
        SemanticPrimitiveType.Text => true,
        SemanticPrimitiveType.Uuid => Guid.TryParseExact(value, "D", out var uuid) && uuid.ToString("D", CultureInfo.InvariantCulture) == value,
        SemanticPrimitiveType.Date => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        SemanticPrimitiveType.DateTime => DateTimeOffset.TryParseExact(value, _dateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _),
        _ => false
    };

    static bool Compare(SemanticComparison comparison, IReadOnlyDictionary<SemanticId, SemanticValue> values)
    {
        var left = Operand(comparison.Left, values);
        var right = Operand(comparison.Right, values);

        return comparison.Operator switch
        {
            SemanticComparisonOperator.Equal => SemanticExpectationComparer.AreEqual(left, right),
            SemanticComparisonOperator.NotEqual => !SemanticExpectationComparer.AreEqual(left, right),
            _ => Ordered(comparison.Operator, left, right)
        };
    }

    static bool Ordered(SemanticComparisonOperator comparison, SemanticValue left, SemanticValue right)
    {
        if (left is not SemanticNumberValue a || right is not SemanticNumberValue b) throw new InvalidSemanticContract("Ordering condition requires numeric operands.");

        return _orderings.TryGetValue(comparison, out var ordered) ? ordered(a.Value, b.Value) : throw new InvalidSemanticContract("Unknown comparison operator.");
    }

    static SemanticValue Operand(SemanticConditionOperand operand, IReadOnlyDictionary<SemanticId, SemanticValue> values) => operand.Property.IsSet ? values[operand.Property] : operand.Value!;
}
