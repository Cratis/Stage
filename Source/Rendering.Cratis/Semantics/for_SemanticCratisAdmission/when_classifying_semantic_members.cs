// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticCratisAdmission;

public class when_classifying_semantic_members
{
    [Fact]
    public void should_classify_every_slice_kind() => AssertCoverage(
        [SemanticSliceKind.StateChange, SemanticSliceKind.StateView, SemanticSliceKind.Automation],
        [SemanticSliceKind.Translate, SemanticSliceKind.Unknown]);

    [Fact]
    public void should_classify_every_type_reference_kind() => AssertCoverage(
        [SemanticTypeReferenceKind.Primitive, SemanticTypeReferenceKind.Concept, SemanticTypeReferenceKind.CompositeType],
        [SemanticTypeReferenceKind.Unknown, SemanticTypeReferenceKind.IdentityReadModel]);

    // STAGE-ESM-016 refuses a model with the Time primitive (ESM v86) before admission reads its types.
    [Fact]
    public void should_classify_every_primitive_type() => AssertCoverage(
        [SemanticPrimitiveType.Uuid, SemanticPrimitiveType.Text, SemanticPrimitiveType.WholeNumber,
            SemanticPrimitiveType.DecimalNumber, SemanticPrimitiveType.Boolean, SemanticPrimitiveType.Date,
            SemanticPrimitiveType.DateTime],
        [SemanticPrimitiveType.Time, SemanticPrimitiveType.Unknown]);

    [Fact]
    public void should_classify_every_validation_rule_kind() => AssertCoverage(
        [SemanticValidationRuleKind.NotEmpty, SemanticValidationRuleKind.Maximum, SemanticValidationRuleKind.Minimum,
            SemanticValidationRuleKind.Equal, SemanticValidationRuleKind.NotEqual, SemanticValidationRuleKind.GreaterThan,
            SemanticValidationRuleKind.GreaterThanOrEqual, SemanticValidationRuleKind.LessThan,
            SemanticValidationRuleKind.LessThanOrEqual, SemanticValidationRuleKind.Length, SemanticValidationRuleKind.AllGreaterThan,
            SemanticValidationRuleKind.AllGreaterThanOrEqual, SemanticValidationRuleKind.Matches, SemanticValidationRuleKind.Checksum,
            SemanticValidationRuleKind.Contains, SemanticValidationRuleKind.NotContains, SemanticValidationRuleKind.StartsWith, SemanticValidationRuleKind.EndsWith, SemanticValidationRuleKind.DecimalPlaces],
        [SemanticValidationRuleKind.Unknown, SemanticValidationRuleKind.RulePredicate, SemanticValidationRuleKind.CodeValidation]);

    [Fact]
    public void should_classify_every_validation_severity() => AssertCoverage(
        [SemanticValidationSeverity.Error],
        [SemanticValidationSeverity.Information, SemanticValidationSeverity.Warning]);

    // Command occurrence values have no exact realization in a command handler; the event-source identity is
    // read from the event context by projections, which the first read capability does not render yet.
    [Fact]
    public void should_classify_every_event_context_value_kind() => AssertCoverage(
        [],
        [SemanticEventContextValueKind.Unknown, SemanticEventContextValueKind.EventSourceIdentity,
            SemanticEventContextValueKind.Occurred, SemanticEventContextValueKind.CausedBySubject,
            SemanticEventContextValueKind.CausedByName, SemanticEventContextValueKind.CausedByUserName]);

    // Mapping expressions support resolved properties and protected read paths; specification values are rendered separately.
    // Refusal values exist only in reaction refusal-branch mappings, which the reactor renderer realizes.
    // One-of selections (Screenplay 4.256) are rejected with STAGE-ESM-006, as the surface ledger records.
    // Invocation values (Screenplay 6.23) exist only in the mappings of an ability invocation: the renderer refuses those of a workflow action or a
    // state entry with STAGE-LIFECYCLE-010, and STAGE-ESM-016 refuses a reaction's until Cratis/Screenplay#1309.
    [Fact]
    public void should_classify_every_mapping_expression_kind() => AssertCoverage(
        [SemanticExpressionKind.Resolved, SemanticExpressionKind.ReadPath],
        [SemanticExpressionKind.Unknown, SemanticExpressionKind.Value, SemanticExpressionKind.EventContext, SemanticExpressionKind.Refusal, SemanticExpressionKind.OneOf, SemanticExpressionKind.InvocationValue, SemanticExpressionKind.Clock, SemanticExpressionKind.IdentityDetail]);

    // Clock values (ESM v61) are not a mapping source here: the command clock admission removes those it renders from the command receipt, and refuses the rest.
    // Admission accepts null only for optional values and arrays only for collections of scalars.
    // The type emitter can construct composites, but specification admission still rejects them.
    [Fact]
    public void should_classify_every_value_kind() => AssertCoverage(
        [SemanticValueKind.Null, SemanticValueKind.Text, SemanticValueKind.Number, SemanticValueKind.Boolean,
            SemanticValueKind.Array],
        [SemanticValueKind.Unknown, SemanticValueKind.Composite]);

    static void AssertCoverage<T>(T[] supported, T[] rejected)
        where T : struct, Enum =>
        Assert.Equal(Enum.GetValues<T>(), supported.Concat(rejected).OrderBy(_ => unchecked((uint)Convert.ToInt32(_))));
}
