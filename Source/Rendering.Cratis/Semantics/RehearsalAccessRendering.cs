// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Scaffolding;
using Cratis.Stage.Rendering.Cratis.Semantics.Policies;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Admits and renders who may use a rehearsal (ESM v77): the availability gates and the policy a caller passes to select it, and
/// who may override availability inside it. Arc evaluates them in this order when a caller selects the rehearsal: availability
/// first, then authorization.
/// </summary>
/// <remarks>
/// The gates render as the expressions the availability engine evaluates for any other part, and the policy as the generated Arc
/// authorization policy a command or query that authorizes with the same Screenplay policy is guarded by. A rehearsal has no command
/// or query to supply policy inputs, so its policy decides over the caller alone.
/// </remarks>
internal static class RehearsalAccessRendering
{
    /// <summary>The diagnostic for a rehearsal policy that cannot decide over the caller alone.</summary>
    internal const string UnsupportedPolicy = "STAGE-ESM-092";

    /// <summary>
    /// Gets the availability gates the rehearsals declare, for selecting them and for overriding availability in them.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <returns>What each gate guards, for diagnostics, and its lines.</returns>
    internal static IEnumerable<(string Owner, ImmutableArray<SemanticAvailabilityRequirement> Requirements)> Gates(SemanticApplicationContext context)
    {
        foreach (var rehearsal in Rehearsals(context))
        {
            if (!rehearsal.Availability.IsDefaultOrEmpty)
            {
                yield return ($"rehearsal '{rehearsal.Name}'", rehearsal.Availability);
            }

            if (rehearsal.Overrides is { Availability.IsDefaultOrEmpty: false } overrides)
            {
                yield return ($"the overrides of rehearsal '{rehearsal.Name}'", overrides.Availability);
            }
        }
    }

    /// <summary>
    /// Refuses a rehearsal policy that cannot be rendered over the caller alone.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <param name="diagnostics">The blocking diagnostics.</param>
    internal static void Admit(SemanticApplicationContext context, List<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var rehearsal in Rehearsals(context))
        {
            Admit(rehearsal.Policy, $"Rehearsal '{rehearsal.Name}' authorizes", context, diagnostics);
            Admit(rehearsal.Overrides?.Policy, $"Rehearsal '{rehearsal.Name}' authorizes its overrides", context, diagnostics);
        }
    }

    /// <summary>
    /// Renders who may use each rehearsal, by the name of the rehearsal.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <returns>The access of every rehearsal that declares any.</returns>
    internal static IReadOnlyDictionary<string, RenderedRehearsalAccess> For(SemanticApplicationContext context)
    {
        var access = new Dictionary<string, RenderedRehearsalAccess>(StringComparer.Ordinal);
        foreach (var rehearsal in Rehearsals(context))
        {
            var overrides = rehearsal.Overrides is { } declared
                ? new RenderedRehearsalOverrides(
                    declared.Permission == SemanticAvailabilityOverridePermission.Widen ? "Widen" : "Narrow",
                    Expressions(declared.Availability),
                    declared.Policy is null ? null : SemanticPolicyNames.PolicyNameOfRehearsal(context, rehearsal.Name, overrides: true))
                : null;
            var policy = rehearsal.Policy is null ? null : SemanticPolicyNames.PolicyNameOfRehearsal(context, rehearsal.Name, overrides: false);
            var gates = Expressions(rehearsal.Availability);
            if (gates.IsEmpty && policy is null && overrides is null) continue;
            access[rehearsal.Name] = new(gates, policy, overrides);
        }

        return access;
    }

    static ImmutableArray<SemanticRehearsal> Rehearsals(SemanticApplicationContext context) =>
        context.Application.Rehearsals.IsDefault ? [] : context.Application.Rehearsals;

    static ImmutableArray<string> Expressions(ImmutableArray<SemanticAvailabilityRequirement> requirements) =>
        requirements.IsDefaultOrEmpty ? [] : [.. requirements.Select(SemanticAvailabilityRendering.ExpressionOf)];

    static void Admit(string? policyName, string owner, SemanticApplicationContext context, List<ArtifactRenderDiagnostic> diagnostics)
    {
        if (policyName is null) return;
        var policy = (context.Application.Policies.IsDefault ? [] : context.Application.Policies)
            .FirstOrDefault(candidate => string.Equals(candidate.Name, policyName, StringComparison.Ordinal));
        var reason = policy switch
        {
            null => "is not declared",
            { Reads.IsDefaultOrEmpty: false } => "reads recorded state",
            _ => Unrenderable(policy.Condition)
        };
        if (reason is null) return;
        diagnostics.Add(new(
            UnsupportedPolicy,
            ArtifactRenderDiagnosticSeverity.Error,
            $"{owner} with policy '{policyName}', which {reason}; a rehearsal has no command or query to supply it, so name a policy over the caller alone (roles, claims with literal values, authentication).",
            context.Application.Id));
    }

    static string? Unrenderable(SemanticPolicyCondition condition) => condition switch
    {
        SemanticOpaquePolicyCondition => "is decided by an implementation that reads a command or query",
        SemanticStatePolicyCondition => "reads recorded state",
        SemanticClaimCondition { TargetKind: not SemanticClaimTargetKind.Literal } claim => $"compares claim '{claim.Claim}' with a value of a command or query",
        SemanticNotPolicyCondition negation => Unrenderable(negation.Operand),
        SemanticLogicalPolicyCondition logical => Unrenderable(logical.Left) ?? Unrenderable(logical.Right),
        _ => null
    };
}
