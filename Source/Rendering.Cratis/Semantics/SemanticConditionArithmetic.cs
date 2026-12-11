// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Evaluates ESM v70 arithmetic in source order, using Decimal even for whole-number inputs.</summary>
internal static class SemanticConditionArithmetic
{
    internal const string HelperType = "CommandConditionArithmetic";
    internal const string ErrorType = "InvalidConditionArithmetic";
    internal const string Overflow = "Condition arithmetic exceeds the Decimal range.";
    internal const string Nonnumeric = "A condition arithmetic operand is missing or not numeric.";

    internal static bool Uses(SemanticCommand command) => command.Requirements.Any(requirement => Uses(requirement.Condition)) ||
        command.Produces.Any(produced => Uses(produced.When));

    internal static bool Uses(SemanticCondition? condition) => condition switch
    {
        SemanticLogicalCondition logical => Uses(logical.Left) || Uses(logical.Right),
        SemanticComparison comparison => !comparison.Left.Arithmetic.IsDefault || !comparison.Right.Arithmetic.IsDefault,
        _ => false
    };

    internal static IEnumerable<SemanticConditionOperand> Operands(SemanticComparison comparison) => comparison.Left.Arithmetic.IsDefault
        ? [comparison.Left, comparison.Right]
        : comparison.Left.Arithmetic.Select(term => term.Operand).Append(comparison.Right);

    internal static bool Compare(
        SemanticComparison comparison,
        IReadOnlyDictionary<SemanticId, SemanticValue> values,
        IReadOnlyDictionary<string, IReadOnlyDictionary<SemanticId, SemanticValue>>? reads = null)
    {
        var left = Sum(comparison.Left.Arithmetic, values, reads);
        var right = Number(comparison.Right, values, reads);
        return comparison.Operator switch
        {
            SemanticComparisonOperator.Equal => left == right,
            SemanticComparisonOperator.NotEqual => left != right,
            SemanticComparisonOperator.GreaterThan => left > right,
            SemanticComparisonOperator.GreaterThanOrEqual => left >= right,
            SemanticComparisonOperator.LessThan => left < right,
            SemanticComparisonOperator.LessThanOrEqual => left <= right,
            _ => throw new InvalidSemanticContract("Condition arithmetic requires a numeric comparison operator.")
        };
    }

    static decimal Sum(
        IEnumerable<SemanticArithmeticTerm> terms,
        IReadOnlyDictionary<SemanticId, SemanticValue> values,
        IReadOnlyDictionary<string, IReadOnlyDictionary<SemanticId, SemanticValue>>? reads)
    {
        var sum = 0m;
        try
        {
            foreach (var term in terms)
            {
                var value = Number(term.Operand, values, reads);
                sum = term.Sign == 1 ? checked(sum + value) : checked(sum - value);
            }
        }
        catch (OverflowException)
        {
            throw new InvalidConditionArithmetic(Overflow);
        }
        return sum;
    }

    static decimal Number(
        SemanticConditionOperand operand,
        IReadOnlyDictionary<SemanticId, SemanticValue> values,
        IReadOnlyDictionary<string, IReadOnlyDictionary<SemanticId, SemanticValue>>? reads)
    {
        var value = operand switch
        {
            { Read: { } read } => reads?.GetValueOrDefault(read)?.GetValueOrDefault(operand.Property),
            { Property.IsSet: true } => values.GetValueOrDefault(operand.Property),
            _ => operand.Value
        };
        return value is SemanticNumberValue number ? number.Value : throw new InvalidConditionArithmetic(Nonnumeric);
    }
}
