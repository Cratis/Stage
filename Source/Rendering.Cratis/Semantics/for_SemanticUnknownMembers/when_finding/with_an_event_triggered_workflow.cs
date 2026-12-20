// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Reflection;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticUnknownMembers.when_finding.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticUnknownMembers.when_finding;

public class with_an_event_triggered_workflow : a_populated_model
{
    ImmutableArray<SemanticUnknownMember> _withTheLedger;
    ImmutableArray<SemanticUnknownMember> _withoutTheTriggerKind;

    void Establish()
    {
        var slices = _model.Application.Modules.SelectMany(module => module.Features).SelectMany(feature => feature.Slices).ToArray();
        var subject = slices.SelectMany(slice => slice.ReadModels).First().Id;
        var packed = slices.SelectMany(slice => slice.Events).First().Id;
        var trigger = new SemanticWorkflowNode("Packed", SemanticWorkflowNodeKind.Trigger) { TriggerKind = SemanticWorkflowTriggerKind.Event, Event = packed };

        // The walker audits members and not versions, so the workflow is attached without model validation.
        var application = _model.Application with { Workflows = [new("Pickup", subject, [trigger], [])] };
        _model = _model with { };
        typeof(ExecutableSemanticModel).GetField("<Application>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_model, application);
    }

    void Because()
    {
        _withTheLedger = SemanticUnknownMembers.Find(_model, _known);
        _known.Remove("SemanticWorkflowTriggerKind.Event");
        _withoutTheTriggerKind = SemanticUnknownMembers.Find(_model, _known);
    }

    [Fact] void should_admit_the_workflow_against_the_audited_ledger() => _withTheLedger.ShouldBeEmpty();
    [Fact] void should_report_the_trigger_kind_when_the_nullable_member_is_missing() => _withoutTheTriggerKind.Any(member => member.Member == "SemanticWorkflowTriggerKind.Event").ShouldBeTrue();
}
