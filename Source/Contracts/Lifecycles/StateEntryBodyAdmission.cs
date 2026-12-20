// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Specifications.Semantic;

namespace Cratis.Stage.Contracts.Lifecycles;

/// <summary>Checks entry bodies before a surface can mistake a transition for execution of its effects.</summary>
internal static class StateEntryBodyAdmission
{
    internal const string Reason = "State-entry bodies (RunBody) have no admitted execution contract in Stage.";

    internal static IEnumerable<LifecycleRefusal> Refusals(SemanticApplication application) =>
        from machine in application.StateMachines
        from state in machine.States
        from entry in state.Entering
        where entry.Kind == SemanticStateEntryKind.RunBody || entry.RequirementId is not null
        select new LifecycleRefusal(LifecycleCodes.StateEntryBody, machine.Name, Describe(machine.Name, state.Name, entry));

    internal static SemanticUnsupportedCapability? ExecutionRefusal(SemanticApplication application) =>
        Refusals(application).FirstOrDefault() is { } body
            ? new(StageExecutionCapability.PlanIssue, body.Owner, $"{body.Code}: {body.Message}")
            : null;

    static string Describe(string machine, string state, SemanticStateEntry entry) =>
        $"State '{state}' in state machine '{machine}' has {entry.Kind} with RequirementId '{entry.RequirementId ?? "(missing)"}'. {Reason}";
}
