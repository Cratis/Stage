// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders property rules against the one validated command receipt instant.
/// </summary>
internal static class SemanticCommandClockValidationRendering
{
    static readonly Dictionary<SemanticValidationRuleKind, string> _operators = new()
    {
        [SemanticValidationRuleKind.Equal] = "==",
        [SemanticValidationRuleKind.NotEqual] = "!=",
        [SemanticValidationRuleKind.GreaterThan] = ">",
        [SemanticValidationRuleKind.GreaterThanOrEqual] = ">=",
        [SemanticValidationRuleKind.LessThan] = "<",
        [SemanticValidationRuleKind.LessThanOrEqual] = "<="
    };

    internal static void Render(CSharpCodeBuilder builder, SemanticValidationRule rule, SemanticCommand command, SemanticApplicationContext context)
    {
        var property = command.Properties.Single(property => property.Id == rule.Property);
        var type = new SemanticTypeSystem(context).Type(property.Type);
        var scalar = property.Type.Kind == SemanticTypeReferenceKind.Concept || property.Type.IsOptional ? "value.Value" : "value";
        var absent = property.Type.IsOptional ? "value is null || " : string.Empty;
        var instant = SemanticCommandClockRendering.ValidationInstant(context);
        var zone = SemanticCommandClockRendering.ValidationZone(context, command);
        var clock = rule.ClockOperand!.AmountFrom is { } reference
            ? ValueOperand(rule.ClockOperand, reference.Property, instant, zone, command, context)
            : SemanticCommandClockRendering.Operand(rule.ClockOperand, instant, zone);
        builder.OpenBlock($"RuleFor<{type}>(_ => _.{context.MemberNames.Property(property)}).Must((command, value, validation) =>")
            .Line($"var operand = {clock};")
            .Line($"validation.MessageFormatter.AppendArgument(\"ClockOperand\", {Format(rule.ClockOperand!)});")
            .Line($"return {absent}{scalar}.CompareTo(operand) {_operators[rule.Kind]} 0;")
            .EndBlock();
        var message = rule.Message ?? SemanticValidationRendering.DefaultMessage(rule with { Operand = SemanticValue.Text("{ClockOperand}") }, SemanticPrimitiveType.DateTime, false);
        var renderedMessage = message.StartsWith("$strings.", StringComparison.Ordinal)
            ? SemanticValidationRendering.LocalizedMessage($"global::{context.RootNamespace}.GeneratedStrings", message)
            : $".WithMessage({CSharpCodeBuilder.StringLiteral(message)})";
        builder.Line($"){renderedMessage}{Severity(rule.Severity)};");
    }

    static string ValueOperand(SemanticClockOperand clock, SemanticId source, string instant, string zone, SemanticCommand command, SemanticApplicationContext context)
    {
        var amount = command.Properties.Single(property => property.Id == source);
        var value = SemanticCommandClockRendering.NumericAmount(amount, $"command.{context.MemberNames.Property(amount)}");
        return SemanticCommandClockRendering.ValueOperand(clock, instant, zone, value, context);
    }

    static string Format(SemanticClockOperand clock) => clock is { Kind: SemanticClockKind.Today } or { DateOf: true }
        ? "operand.ToString(\"yyyy-MM-dd\", global::System.Globalization.CultureInfo.InvariantCulture)"
        : "operand.UtcDateTime.ToString(\"O\", global::System.Globalization.CultureInfo.InvariantCulture)";

    static string Severity(SemanticValidationSeverity severity) => severity switch
    {
        SemanticValidationSeverity.Error => string.Empty,
        SemanticValidationSeverity.Warning => ".WithSeverity(global::Cratis.Arc.Validation.ValidationResultSeverity.Warning)",
        SemanticValidationSeverity.Information => ".WithSeverity(global::Cratis.Arc.Validation.ValidationResultSeverity.Information)",
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticValidationSeverity), severity)
    };
}
