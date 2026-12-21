// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Asserts that a recorded command invocation succeeded or returned a refusal handled by its reaction.
/// </summary>
internal static class SemanticInvocationRefusalAssertion
{
    const string RefusalKind = "global::Cratis.Arc.Commands.CommandRefusalKind";

    internal static SemanticInvocation? ProtectedInvocation(SemanticSpecification specification, SemanticReactionTrigger trigger) =>
        !specification.ThenInvocations.IsDefaultOrEmpty && trigger.Invokes is [{ OnRefused.IsDefaultOrEmpty: false } invocation] ? invocation : null;

    internal static bool CanMatch(SemanticInvocationRefusal branch) => Condition(branch) is not null;

    internal static void Render(CSharpCodeBuilder builder, SemanticInvocation invocation)
    {
        var conditions = invocation.OnRefused.Select(branch => Condition(branch) ??
            throw UnsupportedSemanticRendering.For(nameof(SemanticInvocationRefusal), branch.Selector));
        builder.OpenBlock("[global::Xunit.FactAttribute] void should_succeed_or_return_a_handled_refusal()")
            .Line("var refusal = global::Cratis.Arc.Commands.CommandRefusalExtensions.GetRefusal(_result);")
            .Line($"if (refusal is not null && ({string.Join(" || ", conditions)})) return;")
            .Line("_result.ShouldBeSuccessful();")
            .EndBlock();
    }

    // GetRefusal uses the same constraint reason and detail as ShouldHaveConstraintViolationFor,
    // while excluding infrastructure failures. Named branches match any of the reported constraint names.
    static string? Condition(SemanticInvocationRefusal branch) => branch switch
    {
        { Selector: "any", Constraint: null } => $"refusal.Kind is {RefusalKind}.Validation or {RefusalKind}.Constraint",
        { Selector: "validation", Constraint: null } => $"refusal.Kind == {RefusalKind}.Validation",
        { Selector: "authorization", Constraint: null } => $"refusal.Kind == {RefusalKind}.Authorization",
        { Selector: "constraint", Constraint: null } => $"refusal.Kind == {RefusalKind}.Constraint",
        { Selector: "constraint", Constraint: { } name } when !string.IsNullOrWhiteSpace(name) =>
            $"(refusal.Kind == {RefusalKind}.Constraint && refusal.ConstraintNames.Contains({CSharpCodeBuilder.StringLiteral(name)}))",
        _ => null
    };
}
