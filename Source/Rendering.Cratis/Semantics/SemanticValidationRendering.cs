// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Naming.Imports;
using Cratis.Stage.Rendering.Cratis.Validation;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Checks and emits the reference evaluator's declarative validation predicates.
/// </summary>
internal static class SemanticValidationRendering
{
    internal static bool CanRender(SemanticValidationRule rule) =>
        SafeMessage(rule.Message) && SafeOperand(rule) && (rule.Kind != SemanticValidationRuleKind.Checksum || SemanticChecksumRendering.Algorithm(rule.Operand) is not null) && !(rule.Operand is SemanticNullValue && rule.Kind is SemanticValidationRuleKind.Equal or SemanticValidationRuleKind.NotEqual) && Enum.IsDefined(rule.Severity) && rule.Kind is
            SemanticValidationRuleKind.NotEmpty or SemanticValidationRuleKind.Maximum or SemanticValidationRuleKind.Minimum or
            SemanticValidationRuleKind.Equal or SemanticValidationRuleKind.NotEqual or SemanticValidationRuleKind.GreaterThan or
            SemanticValidationRuleKind.GreaterThanOrEqual or SemanticValidationRuleKind.LessThan or SemanticValidationRuleKind.LessThanOrEqual or
            SemanticValidationRuleKind.Length or SemanticValidationRuleKind.AllGreaterThan or SemanticValidationRuleKind.AllGreaterThanOrEqual or
            SemanticValidationRuleKind.Matches or SemanticValidationRuleKind.Checksum or
            SemanticValidationRuleKind.Contains or SemanticValidationRuleKind.NotContains or
            SemanticValidationRuleKind.StartsWith or SemanticValidationRuleKind.EndsWith or SemanticValidationRuleKind.DecimalPlaces;

    internal static bool SafeMessage(string? message) => message is null ||
        (!message.StartsWith("$strings.", StringComparison.Ordinal) && !message.Any(_ => char.IsControl(_) || char.IsSurrogate(_) || (_ is '{' or '}')));

    internal static bool CanResolve(string? message, SemanticApplicationContext context) =>
        SafeMessage(message) || (message?.StartsWith("$strings.", StringComparison.Ordinal) == true && context.Strings is not null);

    internal static bool CanRender(SemanticValidationRule rule, SemanticApplicationContext context) =>
        (CanRender(rule) || (rule.Message?.StartsWith("$strings.", StringComparison.Ordinal) == true &&
        CanRender(rule with { Message = "Localized validation message" }))) && CanResolve(rule.Message, context);

    internal static bool SafeOperand(SemanticValidationRule rule) => rule.Operand is not SemanticTextValue text ||
        (!text.Value.Any(_ => char.IsControl(_) || char.IsSurrogate(_)) && (rule.Message is not null || rule.Kind is not (SemanticValidationRuleKind.Equal or SemanticValidationRuleKind.NotEqual or
        SemanticValidationRuleKind.Contains or SemanticValidationRuleKind.NotContains or SemanticValidationRuleKind.StartsWith or SemanticValidationRuleKind.EndsWith) ||
        !text.Value.Any(_ => _ is '{' or '}')));

    internal static void Render(CSharpCodeBuilder builder, SemanticValidationRule rule, string property, SemanticPrimitiveType primitive, bool collection, bool concept, bool wrapped = false, bool optional = false, string? rootNamespace = null, ConceptRendering? conceptRendering = null, CSharpCodeBuilder? typeBuilder = null, string? generatedMember = null, bool conceptMessage = false)
    {
        if (conceptMessage && rule.Message is null)
        {
            rule = rule with { Message = DefaultMessage(rule, primitive, true) };
        }

        var value = concept ? "_.Value" : $"_.{generatedMember ?? Identifiers.ToPascalCase(property)}";
        conceptRendering ??= new();
        var ruleFor = conceptRendering.RuleFor;
        var validation = rule.Kind switch
        {
            SemanticValidationRuleKind.NotEmpty when conceptRendering.RendersNotEmpty(primitive, collection, optional) => ".NotEmpty()",
            SemanticValidationRuleKind.Matches => PortableMatchRendering.ValidatorCall(((SemanticTextValue)rule.Operand!).Value),
            _ => $".Must(value => {conceptRendering.Predicate(rule, primitive, collection, wrapped, optional, typeBuilder)})"
        };
        var message = rule.Message ?? DefaultMessage(rule, primitive, concept);
        var severitySuffix = SeveritySuffix(rule.Severity, typeBuilder);
        if (message.StartsWith("$strings.", StringComparison.Ordinal))
        {
            var localized = LocalizedMessage(Name(typeBuilder, rootNamespace!, "GeneratedStrings"), message);
            builder.Line($"{ruleFor}(_ => {value}){validation}{localized}{severitySuffix};");
        }
        else
        {
            builder.Line($"{ruleFor}(_ => {value}){validation}.WithMessage({CSharpCodeBuilder.StringLiteral(message)}){severitySuffix};");
        }
    }

    internal static string ErrorExpression(string message, string rootNamespace)
    {
        var literal = CSharpCodeBuilder.StringLiteral(message);
        return message.StartsWith("$strings.", StringComparison.Ordinal)
            ? $"global::Cratis.Arc.Validation.ValidationResult.Error(global::{rootNamespace}.GeneratedStrings.Resolve({literal}), state: {literal})"
            : $"global::Cratis.Arc.Validation.ValidationResult.Error({literal})";
    }

    // MessageBuilder returns the final text without letting FluentValidation reinterpret quoted ICU braces.
    internal static string LocalizedMessage(string resolver, string message)
    {
        var key = CSharpCodeBuilder.StringLiteral(message);
        return $".Configure(rule => rule.MessageBuilder = _ => {resolver}.Resolve({key})).WithState({key})";
    }

    internal static SemanticPrimitiveType UnderlyingPrimitive(SemanticTypeReference type, SemanticApplicationContext context) =>
        type.Kind == SemanticTypeReferenceKind.Concept ? context.Concepts[type.Target].Primitive : type.Primitive;

    internal static void RenderMatchFields(CSharpCodeBuilder builder, IEnumerable<SemanticValidationRule> rules, string ownerType) =>
        PortableMatchRendering.RenderFields(
            builder,
            rules.Where(rule => rule.Kind == SemanticValidationRuleKind.Matches).Select(rule => ((SemanticTextValue)rule.Operand!).Value),
            ownerType);

    internal static string DefaultMessage(SemanticValidationRule rule, SemanticPrimitiveType primitive, bool concept)
    {
        var operand = rule.Operand switch
        {
            SemanticTextValue text => $"'{text.Value}'",
            SemanticNumberValue number => number.Value.ToString(CultureInfo.InvariantCulture),
            SemanticBooleanValue boolean => boolean.Value ? "true" : "false",
            _ => "null"
        };
        return rule.Kind switch
        {
            SemanticValidationRuleKind.NotEmpty => concept ? "A required concept value is empty." : "A required value is empty.",
            SemanticValidationRuleKind.Maximum when primitive == SemanticPrimitiveType.Text => $"A value must be at most {operand} characters long.",
            SemanticValidationRuleKind.Minimum when primitive == SemanticPrimitiveType.Text => $"A value must be at least {operand} characters long.",
            SemanticValidationRuleKind.Maximum or SemanticValidationRuleKind.LessThanOrEqual => $"A value must be at most {operand}.",
            SemanticValidationRuleKind.Minimum or SemanticValidationRuleKind.GreaterThanOrEqual => $"A value must be at least {operand}.",
            SemanticValidationRuleKind.Equal => $"A value must equal {operand}.",
            SemanticValidationRuleKind.NotEqual => $"A value must not equal {operand}.",
            SemanticValidationRuleKind.GreaterThan => $"A value must be greater than {operand}.",
            SemanticValidationRuleKind.LessThan => $"A value must be less than {operand}.",
            SemanticValidationRuleKind.Length => $"A value must be exactly {operand} characters long.",
            SemanticValidationRuleKind.Matches => "A value must match the required pattern.",
            SemanticValidationRuleKind.Contains => $"A value must contain {operand}.",
            SemanticValidationRuleKind.NotContains => $"A value must not contain {operand}.",
            SemanticValidationRuleKind.DecimalPlaces => $"A value must have at most {operand} decimal places.",
            SemanticValidationRuleKind.StartsWith => $"A value must start with {operand}.",
            SemanticValidationRuleKind.EndsWith => $"A value must end with {operand}.",
            SemanticValidationRuleKind.Checksum => $"A value must end in the exact {operand} check digits.",
            SemanticValidationRuleKind.AllGreaterThan => $"Every value must be greater than {operand}.",
            SemanticValidationRuleKind.AllGreaterThanOrEqual => $"Every value must be at least {operand}.",
            _ => string.Empty
        };
    }

    static string SeveritySuffix(SemanticValidationSeverity severity, CSharpCodeBuilder? typeBuilder)
    {
        var name = severity switch
        {
            SemanticValidationSeverity.Error => "Error",
            SemanticValidationSeverity.Warning => "Warning",
            SemanticValidationSeverity.Information => "Information",
            _ => throw UnsupportedSemanticRendering.For(nameof(SemanticValidationSeverity), severity)
        };
        return name == "Error" ? string.Empty : $".WithSeverity({Name(typeBuilder, "Cratis.Arc.Validation", "ValidationResultSeverity")}.{name})";
    }

    static string Predicate(SemanticValidationRule rule, SemanticPrimitiveType primitive, bool collection, bool wrapped, bool optional, CSharpCodeBuilder? builder)
    {
        var operand = rule.Operand;
        var number = operand is SemanticNumberValue numeric ? numeric.Value.ToString(CultureInfo.InvariantCulture) + "m" : string.Empty;
        var equality = operand switch
        {
            SemanticNullValue => "null",
            SemanticTextValue text => CSharpCodeBuilder.StringLiteral(text.Value),
            SemanticBooleanValue boolean => boolean.Value ? "true" : "false",
            SemanticNumberValue => number,
            _ => string.Empty
        };
        var scalar = wrapped ? "value.Value" : "value";
        var absentPasses = wrapped || optional || collection || primitive == SemanticPrimitiveType.Text ? "value is null || " : string.Empty;
        var element = wrapped ? "element.Value" : "element";
        var measured = primitive == SemanticPrimitiveType.Text && !collection ? $"{scalar}.Length" : scalar;
        var comparison = rule.Kind switch
        {
            SemanticValidationRuleKind.Maximum or SemanticValidationRuleKind.LessThanOrEqual => "<=",
            SemanticValidationRuleKind.Minimum or SemanticValidationRuleKind.GreaterThanOrEqual or SemanticValidationRuleKind.AllGreaterThanOrEqual => ">=",
            SemanticValidationRuleKind.GreaterThan or SemanticValidationRuleKind.AllGreaterThan => ">",
            SemanticValidationRuleKind.LessThan => "<",
            _ => string.Empty
        };
        return rule.Kind switch
        {
            SemanticValidationRuleKind.Equal or SemanticValidationRuleKind.NotEqual or SemanticValidationRuleKind.GreaterThan or SemanticValidationRuleKind.GreaterThanOrEqual or
            SemanticValidationRuleKind.LessThan or SemanticValidationRuleKind.LessThanOrEqual when primitive is SemanticPrimitiveType.Date or SemanticPrimitiveType.DateTime && !collection =>
                DatePredicate(rule, primitive, wrapped, optional, absentPasses, builder),
            SemanticValidationRuleKind.NotEmpty when collection => "value is { Count: > 0 }",
            SemanticValidationRuleKind.NotEmpty => $"!{Name(builder, "System", "String")}.IsNullOrWhiteSpace(value)",
            SemanticValidationRuleKind.Equal when primitive is SemanticPrimitiveType.WholeNumber or SemanticPrimitiveType.DecimalNumber => $"{absentPasses}{scalar} == {number}",
            SemanticValidationRuleKind.NotEqual when primitive is SemanticPrimitiveType.WholeNumber or SemanticPrimitiveType.DecimalNumber => $"{absentPasses}{scalar} != {number}",
            SemanticValidationRuleKind.Equal => $"{absentPasses}{Name(builder, "System", "Object")}.Equals({scalar}, {equality})",
            SemanticValidationRuleKind.NotEqual => $"{absentPasses}!{Name(builder, "System", "Object")}.Equals({scalar}, {equality})",
            SemanticValidationRuleKind.Length => $"{absentPasses}{scalar}.Length == {number}",
            SemanticValidationRuleKind.Matches => $"{absentPasses}{PortableMatchRendering.Predicate(((SemanticTextValue)operand!).Value, scalar)}",
            SemanticValidationRuleKind.Contains => $"{absentPasses}{scalar}.Contains({equality}, {Name(builder, "System", "StringComparison")}.Ordinal)",
            SemanticValidationRuleKind.NotContains => $"{absentPasses}!{scalar}.Contains({equality}, {Name(builder, "System", "StringComparison")}.Ordinal)",
            SemanticValidationRuleKind.StartsWith => $"{absentPasses}{scalar}.StartsWith({equality}, {Name(builder, "System", "StringComparison")}.Ordinal)",
            SemanticValidationRuleKind.EndsWith => $"{absentPasses}{scalar}.EndsWith({equality}, {Name(builder, "System", "StringComparison")}.Ordinal)",
            SemanticValidationRuleKind.DecimalPlaces => $"{absentPasses}{Name(builder, "System", "Math")}.Round({scalar}, {number.TrimEnd('m')}, {Name(builder, "System", "MidpointRounding")}.ToZero) == {scalar}",
            SemanticValidationRuleKind.Checksum => $"{absentPasses}global::Cratis.Concepts.GenerateValue.HasValidChecksum({scalar}, global::Cratis.Concepts.Checksum.{SemanticChecksumRendering.Algorithm(operand)})",
            SemanticValidationRuleKind.AllGreaterThan or SemanticValidationRuleKind.AllGreaterThanOrEqual => $"{absentPasses}value.All(element => {element} {comparison} {number})",
            _ => $"{absentPasses}{measured} {comparison} {number}"
        };
    }

    // Chronological: DateOnly and DateTimeOffset order calendar dates and UTC instants at tick precision, and absence passes.
    static string DatePredicate(SemanticValidationRule rule, SemanticPrimitiveType primitive, bool wrapped, bool optional, string absentPasses, CSharpCodeBuilder? builder)
    {
        var symbol = rule.Kind switch
        {
            SemanticValidationRuleKind.Equal => "==",
            SemanticValidationRuleKind.NotEqual => "!=",
            SemanticValidationRuleKind.GreaterThan => ">",
            SemanticValidationRuleKind.GreaterThanOrEqual => ">=",
            SemanticValidationRuleKind.LessThan => "<",
            _ => "<="
        };
        var scalar = wrapped || optional ? "value.Value" : "value";
        var literal = SemanticDateLiteral.Render(((SemanticTextValue)rule.Operand!).Value, primitive, type => Name(builder, "System", type));

        return $"{absentPasses}{scalar}.CompareTo({literal}) {symbol} 0";
    }

    static string Name(CSharpCodeBuilder? builder, string @namespace, string name, ReferenceContext context = ReferenceContext.Expression)
    {
        var reference = new TypeReference(@namespace, name, 0, context);
        return builder?.Type(reference) ?? reference.Qualified;
    }

    /// <summary>
    /// Carries concept-specific property selection and enum operands for validation rendering.
    /// </summary>
    /// <param name="OptionalType">The optional concept type requiring explicit property selection.</param>
    /// <param name="EnumOperand">The rendered named-value member, when applicable.</param>
    internal sealed record ConceptRendering(string? OptionalType = null, string? EnumOperand = null)
    {
        // Select FluentValidation's property overload: Arc's concept overload replaces absence with default(T).
        internal string RuleFor => OptionalType is null ? "RuleFor" : $"RuleFor<{OptionalType}>";

        internal bool RendersNotEmpty(SemanticPrimitiveType primitive, bool collection, bool optional) =>
            primitive == SemanticPrimitiveType.Text && !collection && !optional && OptionalType is null;

        internal string Predicate(SemanticValidationRule rule, SemanticPrimitiveType primitive, bool collection, bool wrapped, bool optional, CSharpCodeBuilder? builder) =>
            EnumOperand is null
                ? SemanticValidationRendering.Predicate(rule, primitive, collection, (wrapped && collection) || OptionalType is not null, optional, builder)
                : EnumPredicate(rule, optional);

        string EnumPredicate(SemanticValidationRule rule, bool optional) =>
            $"{(optional ? "value is null || " : string.Empty)}value {(rule.Kind == SemanticValidationRuleKind.Equal ? "==" : "!=")} {EnumOperand}";
    }
}
