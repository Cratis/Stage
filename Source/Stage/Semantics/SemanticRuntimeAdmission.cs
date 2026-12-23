// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Lifecycles;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Semantics;

internal sealed record SemanticAdmissionEntry(string Artifact, string Kind, string Status, string? Capability, string? Details);

internal sealed class SemanticRuntimeAdmission
{
    const string TriggerNotExecuted = "Not executed at runtime: there is no way to raise an application trigger yet (Cratis/Stage#957).";

    internal SemanticRuntimeAdmission(SemanticExecutionPlan plan, Func<string, string?>? ruleName = null, SemanticBodyExecution? bodies = null)
    {
        var entries = new List<SemanticAdmissionEntry>();
        var blocking = new List<SemanticAdmissionEntry>();
        entries.AddRange(RangeDegradations(plan));

        // External integrations remain visible without blocking unrelated local behavior.
        // Other unsupported constructs still refuse the model rather than silently losing behavior.
        foreach (var scoped in SemanticRunAdmission.ScopedClockMembers(plan.Model).Where(scoped => string.Equals(scoped.Kind, "readModel", StringComparison.Ordinal) || string.Equals(scoped.Kind, "application", StringComparison.Ordinal)))
        {
            // The clock only matters to the commands and specifications that use it; metadata and ordering never change what runs.
            entries.Add(new(scoped.Member.Owner.ToString(), scoped.Member.OwnerKind, "supported", null, $"STAGE-ESM-016: ESM member {scoped.Member.Member} is not audited and is ignored; properties are ordered canonically and clock constructs are refused per command."));
        }

        foreach (var feature in SemanticRunAdmission.RuntimeModelFeatures(plan.Model))
        {
            if (IsUnraisableTrigger(feature))
            {
                // Nothing in the runtime can raise an application trigger, so only the trigger and its reaction are refused.
                entries.Add(Refused(feature) with { Details = $"{feature.Details} {TriggerNotExecuted}" });
                continue;
            }

            var details = SemanticRunAdmission.RunsAround(plan.Model.Application, feature);
            var entry = details is null ? Refused(feature) : new(feature.Artifact, feature.Kind, "renderedAround", feature.Capability, details);
            entries.Add(entry);
            if (details is null) blocking.Add(entry);
        }
        var duplicateNames = plan.Events.Values.GroupBy(@event => @event.Name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var @event in plan.Events.Values)
        {
            string? problem = null;
            if (@event.Revision != EventContractRevision.Initial)
            {
                problem = "Only the initial event revision can be registered in Chronicle.";
            }
            else if (duplicateNames.Contains(@event.Name))
            {
                problem = "Event name is shared by multiple contracts.";
            }
            else if (@event.Name.Contains('+', StringComparison.Ordinal))
            {
                problem = "Event name contains Chronicle's reserved event-generation separator.";
            }
            entries.Add(new(@event.Id.ToString(), "event", problem is null ? "supported" : "unsupported", problem is null ? null : "EventContract", problem));
        }

        foreach (var command in plan.Commands.Values)
        {
            var (entry, blocksModel) = CommandEntry(plan, command, ruleName, bodies);
            entries.Add(entry);
            if (blocksModel) blocking.Add(entry);
        }

        foreach (var reaction in plan.Reactions)
        {
            var refusal = SemanticPlanAdmission.Check(plan, reaction.Id);
            if (refusal is not null)
            {
                entries.Add(new(reaction.Id.ToString(), "reaction", "unsupported", refusal.Capability.ToString(), refusal.Details));
            }
            else if (!entries.Exists(entry => entry.Artifact == reaction.Id.ToString() && entry.Kind == "reaction"))
            {
                entries.Add(new(reaction.Id.ToString(), "reaction", "supported", null, null));
            }
        }

        entries.AddRange(SemanticProjectionAdmission.LiteralRefusals(plan).Select(refusal =>
            new SemanticAdmissionEntry(refusal.Key.ToString(), "projection", "unsupported", nameof(StageExecutionCapability.Projection), refusal.Value)));

        foreach (var readModel in plan.ReadModels.Values)
        {
            var refusal = SemanticPlanAdmission.Check(plan, readModel.Id);
            entries.Add(new(readModel.Id.ToString(), "readModel", refusal is null ? "supported" : "unsupported", refusal?.Capability.ToString(), refusal?.Details));
        }

        foreach (var query in plan.Queries.Values)
        {
            var refusal = SemanticPlanAdmission.Check(plan, query.Id) ?? SemanticImplementationReach.ForQuery(plan, query, bodies);
            entries.Add(new(query.Id.ToString(), "query", refusal is null ? "supported" : "unsupported", refusal?.Capability.ToString(), refusal?.Details));
        }

        entries.AddRange(plan.Model.Application.GraphQueries
            .Where(query => SemanticRecordedStatePolicies.AreUsedBy(query.Authorization, plan.Model.Application))
            .Select(query => new SemanticAdmissionEntry(query.Id?.ToString() ?? query.Name, "query", "unsupported", nameof(SemanticExecutionCapability.Authorization), SemanticRecordedStatePolicies.GraphQueryDetails(query))));

        foreach (var specification in plan.Specifications.Values)
        {
            // A refused specification does not block the live model; runs report the same typed refusal.
            var refusal = SemanticRunAdmission.Check(plan, specification, bodies);
            entries.Add(SemanticRunAdmission.SpecificationFeatures(specification).FirstOrDefault() is { } feature
                ? Refused(feature)
                : new(specification.Id.ToString(), "specification", refusal is null ? "supported" : "unsupported", refusal?.Capability.ToString(), refusal?.Details));
        }

        AddLifecycleEntries(plan, bodies, entries, blocking);
        Entries = entries;
        Blocking = [.. entries.Where(entry => entry.Kind == "event" && entry.Status == "unsupported"), .. blocking];
    }

    internal IReadOnlyList<SemanticAdmissionEntry> Entries { get; }

    internal IReadOnlyList<SemanticAdmissionEntry> Blocking { get; }

    static void AddLifecycleEntries(SemanticExecutionPlan plan, SemanticBodyExecution? bodies, List<SemanticAdmissionEntry> entries, List<SemanticAdmissionEntry> blocking)
    {
        // Preserve the fail-closed admission for state entry effects; other lifecycle refusals remain local to their owner.
        var lifecycleRefusals = LifecycleAdmission.ForRuntime(plan, bodies);
        foreach (var machine in plan.Model.Application.StateMachines)
        {
            var entry = LifecycleEntry(machine.Name, "stateMachine", lifecycleRefusals);
            entries.Add(entry);
            if (lifecycleRefusals.Any(refusal => refusal.Owner == machine.Name && refusal.Code == LifecycleCodes.StateEntryBody))
            {
                blocking.Add(entry);
            }
        }

        foreach (var workflow in plan.Model.Application.Workflows)
        {
            entries.Add(LifecycleEntry(workflow.Name, "workflow", lifecycleRefusals));
        }
    }

    static bool IsUnraisableTrigger(SemanticAdmissionFeature feature) =>
        feature.Details.StartsWith($"{SemanticVersionFeatures.Automation}:", StringComparison.Ordinal) &&
        (feature.Kind == "trigger" || (feature.Kind == "reaction" && feature.Details.Contains("trigger kind 'ApplicationTrigger'", StringComparison.Ordinal)));

    static SemanticAdmissionEntry LifecycleEntry(string name, string kind, IEnumerable<LifecycleRefusal> refusals)
    {
        var own = refusals.Where(refusal => refusal.Owner == name).ToArray();
        return own.Length == 0
            ? new(name, kind, "supported", null, null)
            : new(name, kind, "unsupported", "Lifecycle", string.Join(' ', own.Select(refusal => $"{refusal.Code}: {refusal.Message}")));
    }

    static (SemanticAdmissionEntry Entry, bool BlocksModel) CommandEntry(SemanticExecutionPlan plan, SemanticCommand command, Func<string, string?>? ruleName, SemanticBodyExecution? bodies)
    {
        if (SemanticRunAdmission.CommandRangeRefusal(plan, command) is { } clockRefusal)
        {
            // The command clock refuses only the commands that use it.
            return (new(command.Id.ToString(), "command", "unsupported", clockRefusal.Capability.ToString(), clockRefusal.Details), false);
        }

        var resultContract = command.Handler is { ResultVersion: 2 } ? " Result contract v2 (may produce) is not executed at runtime yet." : string.Empty;
        if (SemanticPlanAdmission.Check(plan, command.Id) is { } planRefusal)
        {
            return (new(command.Id.ToString(), "command", "unsupported", planRefusal.Capability.ToString(), command.Handler is null ? planRefusal.Details : $"{planRefusal.Details} {BodyDiagnostics.NotExecuted(SemanticImplementationRole.CommandHandler)}{resultContract}"), false);
        }
        if (SemanticRunAdmission.RuntimeCommandFeatures(plan, command, ruleName, bodies).FirstOrDefault() is { } feature)
        {
            // An implementation body refuses only this command, not the live model.
            return (Refused(feature), !SemanticImplementationReach.IsBodyRefusal(feature.Details, bodies));
        }
        if (command.Handler is { } handler && bodies?.Runs(command) != true)
        {
            var refusal = bodies?.Refusal(handler.RequirementId) is { } reason ? $" {reason}" : string.Empty;
            return (new(
                command.Id.ToString(),
                "command",
                "unsupported",
                nameof(SemanticExecutionCapability.ImplementationBody),
                $"STAGE-IMPL-002: Command '{command.Name}' (requirement {handler.RequirementId}). {BodyDiagnostics.NotExecuted(SemanticImplementationRole.CommandHandler)}{resultContract}{refusal}".ReplaceLineEndings(" ")), false);
        }

        return (CommandDestinationEntry(command), false);
    }

    static SemanticAdmissionEntry CommandDestinationEntry(SemanticCommand command)
    {
        var problem = command.Produces.Any(produced => produced.Destination is null && command.Destination?.Value is null)
            ? "A produced fact requires an allocated destination."
            : null;

        return new(
            command.Id.ToString(),
            "command",
            problem is null ? "supported" : "unsupported",
            problem is null ? null : nameof(SemanticExecutionCapability.IdentityAllocation),
            problem);
    }

    static IEnumerable<SemanticAdmissionEntry> RangeDegradations(SemanticExecutionPlan plan)
    {
        if (CratisEsmSupport.Descriptor.Classify(plan.Model.LanguageVersion, plan.Model.SemanticVersion) == EsmVersionStanding.NewerWithinRange)
        {
            yield return new(
                plan.Model.Application.Id.ToString(),
                "application",
                "supported",
                null,
                $"{ArtifactRenderDegradationCodes.NewerEsmWithinDeclaredRange}: ESM pair {plan.Model.LanguageVersion}/{plan.Model.SemanticVersion} is within {CratisEsmSupport.Descriptor.Accepts} but has not been audited by this Stage version.");
        }
    }

    static SemanticAdmissionEntry Refused(SemanticAdmissionFeature feature) =>
        new(feature.Artifact, feature.Kind, "unsupported", feature.Capability, feature.Details);
}
