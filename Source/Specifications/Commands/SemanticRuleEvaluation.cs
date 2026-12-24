// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Specifications.Comparison;

namespace Cratis.Stage.Specifications.Commands;

internal static class SemanticRuleEvaluation
{
    internal static string? FirstFailure(SemanticCommand command, SemanticSpecification specification, SemanticApplication application)
        => Failures(command, specification, application).FirstOrDefault()?.Message;

    internal static IEnumerable<SemanticValidationFailure> Failures(SemanticCommand command, SemanticSpecification specification, SemanticApplication application) =>
        RuleFailures(command, specification, application).Concat(RequirementFailures(command, specification, application: application));

    internal static IEnumerable<SemanticValidationFailure> RuleFailures(SemanticCommand command, SemanticSpecification specification, SemanticApplication application) =>
        RuleFailures(command, specification, application, null);

    internal static IEnumerable<SemanticValidationFailure> RuleFailures(SemanticCommand command, SemanticSpecification specification, SemanticApplication application, SemanticRunContext? run)
    {
        var clock = run is null ? SemanticCommandClock.For(application, command, specification) : run.CommandClock;
        var values = specification.When!.Values.ToDictionary(value => value.TargetProperty, value => value.Value);
        var dateTypes = SemanticDateComparisons.Participants(application, command);
        foreach (var rule in command.Validations)
        {
            // Opaque predicates always use their worker, including properties in chronological comparisons.
            var check = CheckRule(rule, values[rule.Property], values, dateTypes, run, clock);
            if (!Satisfied(check))
            {
                yield return new(rule.Message ?? (rule.Kind == SemanticValidationRuleKind.NotEmpty ? "A required value is empty." : check.Message), rule.Severity);
            }
        }

        foreach (var failure in CommandValidationFailures(command, specification, run).Concat(ConceptFailures(command, values, application, run)))
        {
            yield return failure;
        }
    }

    internal static IEnumerable<SemanticValidationFailure> RequirementFailures(SemanticCommand command, SemanticSpecification specification, IReadOnlyDictionary<string, IReadOnlyDictionary<SemanticId, SemanticValue>>? reads = null, SemanticApplication? application = null, SemanticRunContext? run = null)
    {
        var clock = CommandClockFor(command, specification, application, run);
        var dateTypes = application is null ? null : SemanticDateComparisons.Participants(application, command);
        var values = specification.When!.Values.ToDictionary(value => value.TargetProperty, value => value.Value);
        foreach (var requirement in command.Requirements)
        {
            if (!Condition(requirement.Condition, values, reads, dateTypes, clock))
            {
                yield return new(requirement.Message ?? "Command requirement was not met.", requirement.Severity);
            }
        }
    }

    internal static bool Condition(SemanticCondition condition, IReadOnlyDictionary<SemanticId, SemanticValue> values, IReadOnlyDictionary<string, IReadOnlyDictionary<SemanticId, SemanticValue>>? reads = null, IReadOnlyDictionary<SemanticId, SemanticPrimitiveType>? dateTypes = null, SemanticCommandClock? clock = null) => condition switch
    {
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.And } logical => Condition(logical.Left, values, reads, dateTypes, clock) && Condition(logical.Right, values, reads, dateTypes, clock),
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.Or } logical => Condition(logical.Left, values, reads, dateTypes, clock) || Condition(logical.Right, values, reads, dateTypes, clock),
        SemanticComparison comparison => Compare(comparison, values, reads, dateTypes, clock),
        _ => throw new UnsupportedSemanticMapping()
    };

    internal static bool Satisfies(SemanticValidationRule rule, SemanticValue value) => Satisfied(SemanticValidationRules.Check(rule, value));

    internal static string Message(SemanticValidationRule rule, SemanticValue value, string empty) =>
        rule.Kind == SemanticValidationRuleKind.NotEmpty ? rule.Message ?? empty : SemanticValidationRules.Check(rule, value).Message;

    internal static SemanticRuleCheck ConceptCheck(SemanticValidationRule rule, SemanticValue value, SemanticRunContext? run) =>
        rule.Kind == SemanticValidationRuleKind.RulePredicate && run?.BodyRules is { } bodies
            ? bodies.Check(rule, new(value, value, string.Empty, run.Tenant, null, run.AuthoredOccurrence), run.BodyCancellation)
            : SemanticValidationRules.Check(rule, value);

    internal static IEnumerable<SemanticRuleCheck> ConceptChecks(SemanticValidationRule rule, SemanticValue value, SemanticRunContext? run) =>
        rule.Kind == SemanticValidationRuleKind.CodeValidation
            ? ValidationChecks(rule, new(value, value, string.Empty, run?.Tenant, null, run?.AuthoredOccurrence), run)
            : [ConceptCheck(rule, value, run)];

    internal static bool Satisfies(SemanticRuleCheck check) => Satisfied(check);

    static SemanticCommandClock? CommandClockFor(SemanticCommand command, SemanticSpecification specification, SemanticApplication? application, SemanticRunContext? run)
    {
        if (run is not null) return run.CommandClock;
        return application is null ? DefaultClock(specification) : SemanticCommandClock.For(application, command, specification);
    }

    static SemanticCommandClock? DefaultClock(SemanticSpecification specification) =>
        SemanticRunContext.OccurrenceOf(specification) is { } instant ? new(instant, "UTC") : null;

    static IEnumerable<SemanticValidationFailure> CommandValidationFailures(SemanticCommand command, SemanticSpecification specification, SemanticRunContext? run)
    {
        var artifact = SemanticValue.Composite(specification.When!.Values);
        foreach (var validation in command.CodeValidations)
        {
            var rule = new SemanticValidationRule(default, SemanticValidationRuleKind.CodeValidation, null, null) { RequirementId = validation.RequirementId };
            foreach (var check in ValidationChecks(rule, new(artifact, artifact, string.Empty, run?.Tenant, null, run?.AuthoredOccurrence), run))
            {
                if (!Satisfied(check)) yield return new(check.Message, check.Rule.Severity);
            }
        }
    }

    static IEnumerable<SemanticRuleCheck> ValidationChecks(SemanticValidationRule rule, SemanticRuleContext context, SemanticRunContext? run) =>
        run?.BodyRules is { } bodies ? bodies.CheckValidation(rule, context, run.BodyCancellation) : [SemanticValidationRules.Check(rule, context.Value)];

    static bool Satisfied(SemanticRuleCheck check) => check.Status switch
    {
        SemanticRuleStatus.Satisfied => true,
        SemanticRuleStatus.Failed => false,
        _ => throw Unsupported(check)
    };

    static UnsupportedSemanticMapping Unsupported(SemanticRuleCheck check) =>
        check.Message.StartsWith("STAGE-", StringComparison.Ordinal) ? new(check.Message) : new();

    static SemanticRuleCheck CheckRule(SemanticValidationRule rule, SemanticValue value, IReadOnlyDictionary<SemanticId, SemanticValue> values, IReadOnlyDictionary<SemanticId, SemanticPrimitiveType> dateTypes, SemanticRunContext? run, SemanticCommandClock? clock)
    {
        if (rule.ClockOperand is not null) return clock!.Check(rule, value, values);
        return rule.Kind != SemanticValidationRuleKind.RulePredicate && dateTypes.TryGetValue(rule.Property, out var primitive)
            ? SemanticDateComparisons.Check(rule, value, primitive)
            : CommandCheck(rule, value, run);
    }

    static SemanticRuleCheck CommandCheck(SemanticValidationRule rule, SemanticValue value, SemanticRunContext? run)
    {
        if (rule.Kind != SemanticValidationRuleKind.RulePredicate || run?.BodyRules is not { } bodies) return SemanticValidationRules.Check(rule, value);
        var artifact = SemanticValue.Composite(run.Specification.When!.Values);
        var property = run.Command.Properties.First(member => member.Id == rule.Property).Name;
        return bodies.Check(rule, new(artifact, value, property, run.Tenant, null, run.AuthoredOccurrence), run.BodyCancellation);
    }

    static IEnumerable<SemanticValidationFailure> ConceptFailures(SemanticCommand command, Dictionary<SemanticId, SemanticValue> values, SemanticApplication application, SemanticRunContext? run)
    {
        var byId = application.Concepts.ToDictionary(concept => concept.Id);
        var types = application.Types.ToDictionary(composite => composite.Id);
        return command.Properties.Where(property => !property.IsGenerated)
            .SelectMany(property => run is null
                ? SemanticConceptValues.Validate(property.Type, values[property.Id], byId, types)
                : SemanticConceptValues.Validate(property.Type, values[property.Id], run));
    }

    static bool Compare(SemanticComparison comparison, IReadOnlyDictionary<SemanticId, SemanticValue> values, IReadOnlyDictionary<string, IReadOnlyDictionary<SemanticId, SemanticValue>>? reads, IReadOnlyDictionary<SemanticId, SemanticPrimitiveType>? dateTypes, SemanticCommandClock? clock)
    {
        if (SemanticPresenceTests.IsTest(comparison)) return SemanticPresenceTests.Holds(comparison, values);
        if (!comparison.Left.Arithmetic.IsDefault) return SemanticConditionArithmetic.Compare(comparison, values, reads);
        if (SemanticUtcNow.Uses(comparison)) return clock?.Compare(comparison, values, reads) ?? SemanticUtcNow.Compare(comparison, values, null);
        if (dateTypes?.ContainsKey(comparison.Left.Property) == true)
        {
            return SemanticConditionEvaluator.Evaluate(comparison, values, dateTypes, reads);
        }

        return CompareValues(comparison.Operator, Operand(comparison.Left, values, reads), Operand(comparison.Right, values, reads));
    }

    static bool CompareValues(SemanticComparisonOperator comparison, SemanticValue left, SemanticValue right)
    {
        if (comparison == SemanticComparisonOperator.Equal) return SemanticExpectationComparer.AreEqual(left, right);
        if (comparison == SemanticComparisonOperator.NotEqual) return !SemanticExpectationComparer.AreEqual(left, right);
        return CompareNumbers(comparison, Number(left), Number(right));
    }

    static bool CompareNumbers(SemanticComparisonOperator comparison, decimal left, decimal right) => comparison switch
    {
        SemanticComparisonOperator.GreaterThan => left > right,
        SemanticComparisonOperator.GreaterThanOrEqual => left >= right,
        SemanticComparisonOperator.LessThan => left < right,
        SemanticComparisonOperator.LessThanOrEqual => left <= right,
        _ => throw new UnsupportedSemanticMapping()
    };

    static decimal Number(SemanticValue value) => value is SemanticNumberValue number ? number.Value : throw new UnsupportedSemanticMapping();

    static SemanticValue Operand(SemanticConditionOperand operand, IReadOnlyDictionary<SemanticId, SemanticValue> values, IReadOnlyDictionary<string, IReadOnlyDictionary<SemanticId, SemanticValue>>? reads) => operand switch
    {
        { Read: { } read } => reads![read].GetValueOrDefault(operand.Property, SemanticValue.Null),
        { Property.IsSet: true } => values[operand.Property],
        _ => operand.Value!
    };
}
