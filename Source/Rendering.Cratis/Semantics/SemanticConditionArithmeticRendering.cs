// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Renders the checked Decimal sum used by command requirements and conditional productions.</summary>
internal static class SemanticConditionArithmeticRendering
{
    internal static RenderedFile Render(SemanticApplicationContext context)
    {
        const string helper = SemanticConditionArithmetic.HelperType;
        const string error = SemanticConditionArithmetic.ErrorType;
        var overflow = CSharpCodeBuilder.StringLiteral(SemanticConditionArithmetic.Overflow);
        var nonnumeric = CSharpCodeBuilder.StringLiteral(SemanticConditionArithmetic.Nonnumeric);
        var builder = new CSharpCodeBuilder().Namespace($"{context.RootNamespace}.GeneratedCommands");
        builder.OpenBlock($"internal static class {helper}")
            .OpenBlock("internal static decimal Sum(params (int Sign, object? Value)[] terms)")
            .Line("var result = 0m;")
            .OpenBlock("try")
            .OpenBlock("foreach (var (sign, value) in terms)")
            .Line("var amount = Number(value);")
            .Line("result = sign == 1 ? checked(result + amount) : checked(result - amount);")
            .EndBlock()
            .Line("return result;")
            .EndBlock()
            .OpenBlock("catch (global::System.OverflowException)")
            .Line($"throw new {error}({overflow});")
            .EndBlock()
            .EndBlock()
            .BlankLine()
            .OpenBlock("internal static decimal Number(object? value)")
            .Line("if (value is decimal amount) return amount;")
            .Line("if (value is long whole) return whole;")
            .Line("if (value is int integer) return integer;")
            .Line($"throw new {error}({nonnumeric});")
            .EndBlock()
            .EndBlock()
            .BlankLine()
            .OpenBlock($"internal sealed class {error}(string message) : global::System.Exception(message)")
            .ExpressionMember("internal global::Cratis.Arc.Validation.ValidationResult ToError()", "global::Cratis.Arc.Validation.ValidationResult.Error(Message, reason: global::Cratis.Arc.Validation.ValidationResultReason.MalformedRequest, reasonDetail: \"Stage.ConditionArithmetic\")")
            .ExpressionMember("internal global::FluentValidation.Results.ValidationResult ToValidation()", "new([new global::FluentValidation.Results.ValidationFailure(string.Empty, Message) { ErrorCode = \"Stage.ConditionArithmetic\", CustomState = \"Contract\" }])")
            .EndBlock();
        return new(Path.Combine("GeneratedCommands", $"{helper}.cs"), builder.ToString());
    }
}
