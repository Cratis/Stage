// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Explains each independently unsupported command shape without changing admission.
/// </summary>
internal static partial class SemanticCratisAdmission
{
    /// <summary>
    /// Reports every unsupported command capability, retaining the command diagnostic identity.
    /// </summary>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="slice">The declaring slice.</param>
    /// <param name="command">The command to admit.</param>
    /// <param name="diagnostics">The collected diagnostics.</param>
    /// <returns>Whether all command capabilities are supported.</returns>
    internal static bool ValidateCommandCapabilities(SemanticApplicationContext context, SemanticSlice slice, SemanticCommand command, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var before = diagnostics.Count;
        foreach (var validation in command.CodeValidations)
        {
            ValidateValidationBody(context, validation.RequirementId, SemanticImplementationRole.CommandValidation, command.Id, null, diagnostics);
        }

        ValidateCommandEventProperties(context, slice, command, diagnostics);
        foreach (var property in command.Properties.Where(property => !TypeExists(context, property.Type)))
        {
            diagnostics.Add(CommandCapability(command, $"property '{property.Name}' has an unresolved type; Stage cannot emit its C# type. Declare a supported primitive, concept, or composite type."));
        }

        ValidateCommandRules(context, command, diagnostics);
        ValidateCommandRequirements(context, command, diagnostics);
        ValidateOptionalCommandConcepts(context, command, diagnostics);
        ValidateDecisionReads(context, command, diagnostics);
        if (command.Handler is not null && !HasCommandOutcome(command))
        {
            diagnostics.Add(CommandCapability(command, "has no outcome; Stage cannot emit a handler without a produced event or response. Add a produces or returns clause."));
        }

        return diagnostics.Count == before;
    }

    static void ValidateCommandEventProperties(SemanticApplicationContext context, SemanticSlice slice, SemanticCommand command, List<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var @event in slice.Events)
        {
            var optionalDetails = SemanticIdentityDetailRendering.OptionalTargets(context, @event.Id);
            foreach (var property in @event.Properties)
            {
                if (!TypeExists(context, property.Type, @event.Id))
                {
                    diagnostics.Add(CommandCapability(command, $"event '{@event.Name}' property '{property.Name}' has an unresolved type; Stage cannot emit its C# type. Declare a supported primitive, concept, or composite type."));
                }

                if (property.Type.IsOptional && !optionalDetails.Contains(property.Id))
                {
                    diagnostics.Add(CommandCapability(command, $"event '{@event.Name}' property '{property.Name}' is optional; Cratis events have no optional properties. Make it required (in Studio's model board, tick 'Required' on the property) or remove it."));
                }
            }
        }
    }

    static void ValidateCommandRules(SemanticApplicationContext context, SemanticCommand command, List<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var rule in command.Validations)
        {
            var property = command.Properties.Single(property => property.Id == rule.Property);
            var label = rule.Name ?? rule.Kind.ToString();
            if (rule.Kind is SemanticValidationRuleKind.RulePredicate or SemanticValidationRuleKind.CodeValidation)
            {
                ValidateRuleBody(context, rule, command.Id, property, diagnostics);
            }
            else if (!SemanticValidationRendering.CanRender(rule, context))
            {
                diagnostics.Add(CommandCapability(command, $"validation '{label}' on property '{property.Name}' cannot be rendered: {ValidationRenderingReason(rule, context)}"));
            }

            if (property.Type.Kind != SemanticTypeReferenceKind.Concept || !context.Concepts.TryGetValue(property.Type.Target, out var concept))
            {
                continue;
            }

            if (property.Type.IsOptional && concept.Primitive is SemanticPrimitiveType.WholeNumber or SemanticPrimitiveType.DecimalNumber or SemanticPrimitiveType.Boolean &&
                (property.Type.IsCollection || rule.Kind == SemanticValidationRuleKind.NotEmpty))
            {
                diagnostics.Add(CommandCapability(command, $"validation '{label}' on optional property '{property.Name}' uses {concept.Primitive} concept '{concept.Name}'; only absence-passing scalar comparisons are supported. Collection rules and 'not empty' remain unsupported. Make the property non-optional only if absence is not part of the contract, or keep this shape unsupported (Cratis/Stage#419)."));
            }

            if (HasUnsupportedNamedValueRule(rule, property.Type, concept))
            {
                diagnostics.Add(CommandCapability(command, $"validation '{label}' on property '{property.Name}' uses concept '{concept.Name}' with named values; only scalar equality and inequality against a declared member are supported. Collection rules, 'not empty', ordering, and other predicates remain unsupported (Cratis/Stage#962)."));
            }
        }
    }

    static bool HasUnsupportedNamedValueRule(SemanticValidationRule rule, SemanticTypeReference type, SemanticConcept concept) =>
        !concept.Values.IsEmpty && !IsNamedValueComparison(rule, type, concept);

    static bool IsNamedValueComparison(SemanticValidationRule rule, SemanticTypeReference type, SemanticConcept concept)
    {
        if (type.IsCollection) return false;
        if (rule.Kind is not (SemanticValidationRuleKind.Equal or SemanticValidationRuleKind.NotEqual)) return false;
        return rule.Operand is SemanticTextValue member && concept.Values.Contains(member.Value, StringComparer.Ordinal);
    }

    static string ValidationRenderingReason(SemanticValidationRule rule, SemanticApplicationContext context)
    {
        if (!SemanticValidationRendering.CanResolve(rule.Message, context))
        {
            return MessageRenderingReason(rule.Message);
        }

        if (!SemanticValidationRendering.SafeOperand(rule))
        {
            return "the text operand cannot be preserved in the generated predicate or default message. Use text without control or surrogate characters, and an explicit safe message for braces in equality operands.";
        }

        if (rule.Operand is SemanticNullValue && rule.Kind is SemanticValidationRuleKind.Equal or SemanticValidationRuleKind.NotEqual)
        {
            return "null equality is not supported by the generated predicate. Use supported declarative validation with equivalent semantics, or keep this shape unsupported (Cratis/Stage#409).";
        }

        if (!Enum.IsDefined(rule.Severity))
        {
            return $"severity '{rule.Severity}' has no generated equivalent. Use Error, Warning, or Information severity.";
        }

        return $"rule kind '{rule.Kind}' has no faithful generated validator. Use a supported declarative rule, or keep this shape unsupported (Cratis/Stage#409).";
    }

    static string MessageRenderingReason(string? message) => message?.StartsWith("$strings.", StringComparison.Ordinal) == true
        ? $"message '{message}' has no strings catalog. Supply the companion .strings files and default locale in the render profile."
        : "the message contains formatting, control, or surrogate characters that FluentValidation cannot preserve. Use a literal message without these characters.";

    static void ValidateCommandRequirements(SemanticApplicationContext context, SemanticCommand command, List<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var (requirement, index) in command.Requirements.Select((requirement, index) => (requirement, index)))
        {
            var properties = string.Join(", ", RequirementProperties(requirement.Condition, command, context));
            var label = $"requirement #{index + 1} ({properties})";
            if (!SemanticRequirementRendering.CanRender(requirement, command, context))
            {
                var reason = RequirementRenderingReason(requirement, command, context);
                diagnostics.Add(CommandCapability(command, $"{label} cannot be rendered: {reason}"));
            }

            // A protected command's requirements are guards in Handle, which runs after Arc's graph validation: request concepts fail first, then the reads, then the requirements.
            if (!command.Reads.IsEmpty) continue;

            var refusals = command.Properties.Where(property => !property.IsGenerated && HasValidatedConcept(context, property.Type, []))
                .Select(property => (Property: property, Reason: CanInlineConceptRules(context, command, property, out var reason) ? string.Empty : reason))
                .Where(candidate => candidate.Reason.Length > 0);
            foreach (var (property, reason) in refusals)
            {
                diagnostics.Add(CommandCapability(command, $"{label} is combined with validated concept property '{property.Name}'; {reason} Model equivalent rules at one validation level, or keep this combination unsupported (Cratis/Stage#840)."));
            }
        }
    }

    static bool CanInlineConceptRules(SemanticApplicationContext context, SemanticCommand command, SemanticProperty property, out string reason)
    {
        if (property.Type.Kind != SemanticTypeReferenceKind.Concept)
        {
            reason = "Arc validates concepts nested in composite properties after the command validator, so command rules, concept rules and requirements cannot keep the reference order.";
        }
        else if (property.Type.IsCollection)
        {
            reason = "concept collections cannot inline their element rules at the command validation level.";
        }
        else
        {
            reason = ScalarConceptReason(context.Concepts[property.Type.Target]);
        }

        return reason.Length == 0;

        string ScalarConceptReason(SemanticConcept concept)
        {
            if (!concept.Values.IsEmpty) return "named-value concepts cannot inline their rules at the command validation level.";
            if (concept.Primitive is SemanticPrimitiveType.Date or SemanticPrimitiveType.DateTime) return "date and date-time concepts cannot inline their rules at the command validation level.";
            if (concept.Validations.Any(rule => rule.Kind == SemanticValidationRuleKind.Checksum || !SemanticValidationRendering.CanRender(rule, context))) return "the concept rules cannot all be rendered at the command validation level.";
            if (!command.CodeValidations.IsEmpty) return "the command's code validations have no portable order relative to concept rules.";
            if (property.Type.IsOptional && !HasNullPassingScalarConcept(context, property.Type)) return "the optional concept's rules do not pass absence at the command validation level.";
            return string.Empty;
        }
    }

    static string RequirementRenderingReason(SemanticRequirement requirement, SemanticCommand command, SemanticApplicationContext context)
    {
        if (!SemanticValidationRendering.CanResolve(requirement.Message, context))
        {
            return MessageRenderingReason(requirement.Message);
        }

        if (!Enum.IsDefined(requirement.Severity))
        {
            return $"severity '{requirement.Severity}' has no generated equivalent. Use Error, Warning, or Information severity.";
        }

        return ConditionRenderingReason(requirement.Condition, command, context);
    }

    static string ConditionRenderingReason(SemanticCondition condition, SemanticCommand command, SemanticApplicationContext context)
    {
        if (SemanticConditionArithmetic.Uses(condition))
            return $"the {nameof(SemanticConditionOperand.Arithmetic)} operand shape is unsupported. Use numeric scalar operands with arithmetic on the left of the comparison.";

        var referenced = RequirementProperties(condition, command, context);
        var hasNamedValues = command.Properties.Any(property => IsNamedValueRequirementProperty(property, referenced, context));
        return hasNamedValues
            ? "named-value conditions support only equality and inequality over required scalar properties, against a declared member or a property of the same concept. Optional operands, collections, different concepts, and ordering remain unsupported (Cratis/Stage#962)."
            : "the condition has no faithful generated guard. Use supported comparisons over non-optional scalar command properties without named concept values, or keep this shape unsupported (Cratis/Stage#409).";
    }

    static bool IsNamedValueRequirementProperty(SemanticProperty property, IEnumerable<string> referenced, SemanticApplicationContext context)
    {
        if (!referenced.Contains(property.Name, StringComparer.Ordinal)) return false;
        if (property.Type.Kind != SemanticTypeReferenceKind.Concept) return false;
        return !context.Concepts[property.Type.Target].Values.IsEmpty;
    }

    static IEnumerable<string> RequirementProperties(SemanticCondition condition, SemanticCommand command, SemanticApplicationContext context) => condition switch
    {
        SemanticLogicalCondition logical => RequirementProperties(logical.Left, command, context).Concat(RequirementProperties(logical.Right, command, context)).Distinct(StringComparer.Ordinal),
        SemanticComparison comparison => command.Properties.Where(property => SemanticConditionArithmetic.Operands(comparison).Any(operand => operand.Read is null && operand.Property == property.Id))
            .Select(property => property.Name)
            .Concat(ReadOperandLabels(comparison, command, context)),
        _ => ["unsupported condition"]
    };

    static IEnumerable<string> ReadOperandLabels(SemanticComparison comparison, SemanticCommand command, SemanticApplicationContext context)
    {
        var scope = new SemanticReadScope(command, context);

        return SemanticConditionArithmetic.Operands(comparison).Where(operand => operand.Read is not null)
            .Select(operand => scope.Property(operand.Read!, operand.Property) is { } property ? $"{operand.Read}.{property.Name}" : $"{operand.Read}.?");
    }

    static void ValidateOptionalCommandConcepts(SemanticApplicationContext context, SemanticCommand command, List<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var property in command.Properties)
        {
            if (property.Type is { Kind: SemanticTypeReferenceKind.Concept, IsOptional: true } &&
                !context.Concepts[property.Type.Target].Validations.IsEmpty &&
                !HasNullPassingScalarConcept(context, property.Type))
            {
                var reason = property.Type.IsCollection || !context.Concepts[property.Type.Target].Values.IsEmpty
                    ? "only scalar concepts without named values are supported for optional validated properties. Collections and named-value concepts remain unsupported"
                    : "Arc graph validation skips null concepts and cannot preserve absence-rejecting concept rules. Only absence-rejecting rules block optional scalar concepts without named values";
                diagnostics.Add(CommandCapability(command, $"optional property '{property.Name}' uses validated concept '{context.Concepts[property.Type.Target].Name}'; {reason}. Make the property non-optional only if absence is not part of the contract, or keep this shape unsupported (Cratis/Stage#409)."));
            }

            if (property.Type.Kind == SemanticTypeReferenceKind.CompositeType && HasOptionalRequiredConcept(context, property.Type, []))
            {
                var nested = string.Join(", ", OptionalValidatedConceptProperties(context, property.Type, property.Name, []));
                diagnostics.Add(CommandCapability(command, $"composite property '{property.Name}' contains optional validated concept properties '{nested}'; Arc graph validation skips null concepts and cannot preserve the reference evaluator's nested concept rules. Make the nested validated concept non-optional only if absence is not part of the contract, or keep this shape unsupported (Cratis/Stage#409)."));
            }
        }
    }

    static bool HasNullPassingScalarConcept(SemanticApplicationContext context, SemanticTypeReference type) =>
        !type.IsCollection && context.Concepts[type.Target].Values.IsEmpty &&
        context.Concepts[type.Target].Validations.All(rule => rule.Kind is
            SemanticValidationRuleKind.Maximum or SemanticValidationRuleKind.Minimum or
            SemanticValidationRuleKind.Equal or SemanticValidationRuleKind.NotEqual or
            SemanticValidationRuleKind.GreaterThan or SemanticValidationRuleKind.GreaterThanOrEqual or
            SemanticValidationRuleKind.LessThan or SemanticValidationRuleKind.LessThanOrEqual or
            SemanticValidationRuleKind.Length or SemanticValidationRuleKind.Matches or
            SemanticValidationRuleKind.Contains or SemanticValidationRuleKind.NotContains or
            SemanticValidationRuleKind.StartsWith or SemanticValidationRuleKind.EndsWith or SemanticValidationRuleKind.DecimalPlaces);

    static bool HasUnsupportedOptionalConcept(SemanticApplicationContext context, SemanticTypeReference type) =>
        type is { Kind: SemanticTypeReferenceKind.Concept, IsOptional: true } &&
        !context.Concepts[type.Target].Validations.IsEmpty && !HasNullPassingScalarConcept(context, type);

    static IEnumerable<string> OptionalValidatedConceptProperties(SemanticApplicationContext context, SemanticTypeReference type, string path, HashSet<SemanticId> visited)
    {
        if (type.Kind != SemanticTypeReferenceKind.CompositeType || !visited.Add(type.Target))
        {
            yield break;
        }

        foreach (var property in context.Types[type.Target].Properties)
        {
            var nestedPath = $"{path}.{property.Name}";
            if (HasUnsupportedOptionalConcept(context, property.Type))
            {
                yield return $"{nestedPath} ({context.Concepts[property.Type.Target].Name})";
            }

            foreach (var nested in OptionalValidatedConceptProperties(context, property.Type, nestedPath, [.. visited]))
            {
                yield return nested;
            }
        }
    }

    static ArtifactRenderDiagnostic CommandCapability(SemanticCommand command, string reason) =>
        Error("STAGE-ESM-005", $"Command '{command.Name}' {reason}", command.Id);
}
