// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Syntax;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSurfaceLedger;

/// <summary>
/// Guards the audited Screenplay semantic surface against drift.
/// </summary>
public class when_auditing_the_executable_model : given.the_executable_surface
{
    IReadOnlyDictionary<string, SemanticSurfaceDisposition> _ledger = null!;
    string[] _missing = [];
    string[] _stale = [];
    string[] _invalid = [];
    int _count;

    void Establish() => _ledger = SemanticSurfaceLedger.Entries;

    void Because()
    {
        var actual = EnumerateSurface().ToHashSet(StringComparer.Ordinal);
        var ledger = _ledger;
        _count = actual.Count;
        _missing = [.. actual.Except(ledger.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        _stale = [.. ledger.Keys.Except(actual, StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        _invalid = [.. ledger.Where(entry => entry.Value.Kind switch
            {
                SemanticSurfaceDispositionKind.Rendered => entry.Value.Detail.Length != 0,
                SemanticSurfaceDispositionKind.Rejected => !IsDiagnosticCode(entry.Value.Detail),
                SemanticSurfaceDispositionKind.Ignored => string.IsNullOrWhiteSpace(entry.Value.Detail),
                _ => true
            }).Select(entry => entry.Key).Order(StringComparer.Ordinal)];
    }

    [Fact]
    void should_cover_every_member_without_stale_or_invalid_entries() =>
        Assert.True(_count > 0 && _missing.Length == 0 && _stale.Length == 0 && _invalid.Length == 0,
            $"Audited {_count} semantic members. Missing ({_missing.Length}): {string.Join(", ", _missing)}; " +
            $"Stale ({_stale.Length}): {string.Join(", ", _stale)}; Invalid ({_invalid.Length}): {string.Join(", ", _invalid)}");

    [Fact]
    public void should_keep_code_provided_values_refused() =>
        _ledger["SemanticCodeProvideSource.Implementation"].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    [Fact]
    public void should_pass_action_presentation_through_the_scene_bridge_without_backend_behavior() =>
        SemanticSurfaceLedger.RetainedSyntaxEntries[$"{nameof(ScreenActionSyntax)}.{nameof(ScreenActionSyntax.Presentation)}"].ShouldEqual(new(SemanticSurfaceDispositionKind.Ignored,
            "Presentation is retained-source UI metadata passed through the Screenplay-to-Scene bridge; it changes no backend behavior."));

    [Theory]
    [InlineData("SemanticApplication.TimeZone")]
    [InlineData("SemanticTimeZone.Configurable")]
    [InlineData("SemanticTimeZone.Id")]
    [InlineData("SemanticCommand.Calendar")]
    [InlineData("SemanticCommandCalendar.ContextMember")]
    [InlineData("SemanticCommandCalendar.TimeZone")]
    [InlineData("SemanticClockOperand.Amount")]
    [InlineData("SemanticClockOperand.DateOf")]
    [InlineData("SemanticClockOperand.Kind")]
    [InlineData("SemanticClockOperand.Unit")]
    [InlineData("SemanticClockKind.Now")]
    [InlineData("SemanticClockKind.Today")]
    [InlineData("SemanticClockUnit.Day")]
    [InlineData("SemanticClockUnit.Hour")]
    [InlineData("SemanticClockUnit.Minute")]
    [InlineData("SemanticConditionOperand.Clock")]
    [InlineData("SemanticConditionOperand.DateOf")]
    [InlineData("SemanticValidationRule.ClockOperand")]
    [InlineData("SemanticSpecification.GivenTimeZone")]
    public void should_keep_clock_and_calendar_members_outside_the_admitted_pairs(string member) =>
        _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rejected, "STAGE-ESM-016"));

    [Theory]
    [InlineData("SemanticInvocation.System")]
    [InlineData("SemanticInvocation.Ability")]
    [InlineData("SemanticInvocation.Inputs")]
    [InlineData("SemanticInvocation.Branches")]
    [InlineData("SemanticInvocationBranch.Selector")]
    [InlineData("SemanticInvocationBranch.Produces")]
    [InlineData("SemanticAbilityAnswer.Outcome")]
    [InlineData("SemanticAbilityAnswerKind.Returned")]
    [InlineData("SemanticAbilityAnswerKind.Pending")]
    [InlineData("SemanticAbilityFieldValue.Value")]
    [InlineData("SemanticSpecification.GivenAbilityAnswers")]
    public void should_keep_reaction_ability_invocations_gated(string member) =>
        _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rejected, "STAGE-ESM-016"));

    [Theory]
    [InlineData("SemanticStateEntry.RequirementId")]
    [InlineData("SemanticStateEntryKind.RunBody")]
    public void should_refuse_state_entry_bodies_by_name(string member) =>
        _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rejected, "STAGE-LIFECYCLE-011"));

    [Theory]
    [InlineData("SemanticStateEntry.Ability")]
    [InlineData("SemanticStateEntryKind.InvokeAbility")]
    [InlineData("SemanticAbilityInputMapping.Source")]
    [InlineData("SemanticInvocationValueExpression.Member")]
    [InlineData("SemanticExpressionKind.InvocationValue")]
    [InlineData("SemanticWorkflowNode.Ability")]
    public void should_run_lifecycle_ability_invocations_in_the_runtime_only(string member) =>
        _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rejected, "STAGE-LIFECYCLE-010"));

    [Theory]
    [InlineData("SemanticApplication.ContextMembers")]
    [InlineData("SemanticReadModel.PropertyOrder")]
    public void should_keep_the_v37_members_outside_the_audited_v38_pair(string member) =>
        _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rejected, "STAGE-ESM-016"));

    [Theory]
    [InlineData("SemanticApplication.Graphs")]
    [InlineData("SemanticApplication.GraphProjections")]
    [InlineData("SemanticApplication.GraphSpecifications")]
    [InlineData("SemanticGraphNode.Label")]
    [InlineData("SemanticGraphEdge.IdentifiedBy")]
    [InlineData("SemanticGraphHandler.Detach")]
    [InlineData("SemanticGraphMapping.Operation")]
    [InlineData("SemanticGraphSpecification.GivenGraphs")]
    [InlineData("SemanticGraphElementStep.Absent")]
    public void should_classify_graph_members_as_rendered(string member) => _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    [Theory]
    [InlineData("SemanticEventContract.Visibility")]
    [InlineData("SemanticEventContract.Origin")]
    [InlineData("SemanticEventVisibility.Public")]
    [InlineData("SemanticProjection.Target")]
    [InlineData("SemanticProjectionTargetKind.Event")]
    [InlineData("SemanticSlice.Direction")]
    [InlineData("SemanticTranslationDirection.Inbound")]
    [InlineData("SemanticTranslationDirection.Outbound")]
    [InlineData("SemanticSliceKind.Translate")]
    [InlineData("SemanticCapture.EventsSource")]
    [InlineData("SemanticCaptureEventsSource.Events")]
    [InlineData("SemanticCaptureCondition.Kind")]
    [InlineData("SemanticCaptureConditionKind.Added")]
    [InlineData("SemanticCaptureConditionKind.AnyChanged")]
    [InlineData("SemanticCaptureConditionKind.AllChanged")]
    [InlineData("SemanticCaptureConditionKind.Transition")]
    [InlineData("SemanticCaptureConditionKind.Removed")]
    public void should_classify_translation_members_as_rendered(string member) => _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    [Theory]
    [InlineData("SemanticApplication.StateMachines")]
    [InlineData("SemanticApplication.Workflows")]
    [InlineData("SemanticWorkflowNode.Kind")]
    public void should_render_lifecycle_members(string member) => _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    [Fact] void should_keep_expression_capture_guards_refused() => _ledger["SemanticCaptureConditionKind.Expression"].ShouldEqual(new(SemanticSurfaceDispositionKind.Rejected, "STAGE-ESM-024"));

    [Fact] void should_admit_event_target_reducers() => _ledger["SemanticReducer.Target"].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    [Theory]
    [InlineData("SemanticSpecification.WhenAppended")]
    [InlineData("SemanticSpecificationAppend.EventContract")]
    [InlineData("SemanticSpecificationAppend.EventSource")]
    [InlineData("SemanticSpecificationAppend.Values")]
    [InlineData("SemanticSpecificationAppend.Route")]
    [InlineData("SemanticProducedEvent.Route")]
    [InlineData("SemanticReaction.From")]
    [InlineData("SemanticReaction.RunsAs")]
    [InlineData("SemanticReactionIdentity.Kind")]
    [InlineData("SemanticReactionIdentity.Roles")]
    [InlineData("SemanticReactionIdentityKind.System")]
    [InlineData("SemanticReducer.From")]
    [InlineData("SemanticObserverFilter.Source")]
    [InlineData("SemanticObserverFilter.Stream")]
    public void should_classify_supported_identities_and_filters_as_rendered(string member) => _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    [Theory]
    [InlineData("SemanticReactionTrigger.RequirementId")]
    [InlineData("SemanticReactionTriggerKind.Unknown")]
    [InlineData("SemanticReactionTriggerKind.Interval")]
    [InlineData("SemanticReactionTriggerKind.Schedule")]
    [InlineData("SemanticReactionTriggerKind.Startup")]
    [InlineData("SemanticReactionTriggerKind.Shutdown")]
    public void should_keep_other_trigger_kinds_and_opaque_bodies_refused(string member) => _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rejected, "STAGE-ESM-024"));

    [Theory]
    [InlineData("SemanticApplication.Triggers")]
    [InlineData("SemanticApplicationTrigger.Id")]
    [InlineData("SemanticApplicationTrigger.Name")]
    [InlineData("SemanticApplicationTrigger.Properties")]
    [InlineData("SemanticReactionTriggerKind.ApplicationTrigger")]
    [InlineData("SemanticExpressionRootKind.Trigger")]
    public void should_render_the_application_occurrence_subset(string member) => _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void should_render_reaction_side_effect_combinations(bool produces, bool invokes) => SemanticSurfaceLedger.ReactionSideEffectShapes[(produces, invokes)].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    [Theory]
    [InlineData("SemanticSliceKind.Automation")]
    [InlineData("SemanticReactionTriggerKind.Event")]
    [InlineData("SemanticSlice.Reactions")]
    [InlineData("SemanticReactionTrigger.Where")]
    [InlineData("SemanticInvocation.Mappings")]
    public void should_render_event_reactions(string member) => _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    [Theory]
    [InlineData("SemanticCommand.Handler")]
    [InlineData("SemanticImplementationRequirement.Hints")]
    [InlineData("SemanticImplementationRequirement.IsProvisional")]
    [InlineData("SemanticImplementationRequirement.IsAmbiguous")]
    [InlineData("SemanticAttachmentResolution.Pending")]
    [InlineData("SemanticExecutionCapability.ImplementationBody")]
    public void should_keep_described_implementation_members_refused(string member) => _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rejected, "STAGE-IMPL-002"));

    [Theory]
    [InlineData("SemanticCommandHandler.RequirementId")]
    [InlineData("SemanticCommandHandler.ResultVersion")]
    [InlineData("SemanticCommandHandler.PossibleEvents")]
    [InlineData("SemanticExpressionKind.OneOf")]
    [InlineData("SemanticOneOfExpression.CollectionProperty")]
    public void should_render_the_result_v2_members(string member) => _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    [Theory]
    [InlineData("SemanticApplication.ReactionProductionMode")]
    [InlineData("SemanticReactionProductionMode.Atomic")]
    public void should_render_atomic_reaction_batches(string member) => _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    [Theory]
    [InlineData("SemanticApplication.CommandReadMode")]
    [InlineData("SemanticCommandReadMode.Protected")]
    [InlineData("SemanticCommand.Reads")]
    [InlineData("SemanticDecisionRead.Name")]
    [InlineData("SemanticDecisionRead.ReadModel")]
    [InlineData("SemanticDecisionRead.Key")]
    [InlineData("SemanticDecisionRead.Presence")]
    [InlineData("SemanticDecisionReadPresence.Required")]
    [InlineData("SemanticConditionOperand.Read")]
    [InlineData("SemanticExpressionKind.ReadPath")]
    [InlineData("SemanticReadPathExpression.Read")]
    [InlineData("SemanticReadPathExpression.PropertyId")]
    public void should_render_protected_command_reads(string member) => _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    [Theory]
    [InlineData("SemanticKeyedQuery.KeyParts", "STAGE-ESM-047")]
    [InlineData("SemanticQueryKeyPart.Id", "STAGE-ESM-047")]
    [InlineData("SemanticQueryKeyPart.Name", "STAGE-ESM-047")]
    [InlineData("SemanticQueryKeyPart.Type", "STAGE-ESM-047")]
    [InlineData("SemanticQueryKeyPart.KeyProperty", "STAGE-ESM-047")]
    public void should_keep_key_parts_lookups_refused(string member, string code) => _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rejected, code));

    [Theory]
    [InlineData("SemanticProjectionPartsKey.Parts")]
    [InlineData("SemanticProjectionKeyKind.Parts")]
    [InlineData("SemanticProjectionKeyPart.Property")]
    [InlineData("SemanticProjectionKeyPart.Value")]
    public void should_render_composite_read_model_keys(string member) => _ledger[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    static bool IsDiagnosticCode(string code) =>
        ((code.StartsWith("STAGE-ESM-", StringComparison.Ordinal) && code.Length == 13) ||
         (code.StartsWith("STAGE-IMPL-", StringComparison.Ordinal) && code.Length == 14) ||
         (code.StartsWith("STAGE-LIFECYCLE-", StringComparison.Ordinal) && code.Length == 19)) &&
        code.AsSpan(code.Length - 3).ToString().All(char.IsAsciiDigit);
}
