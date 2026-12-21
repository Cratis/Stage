// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using Cratis.Stage.Contracts.Rendering;

namespace Cratis.Stage.Conformance.Specs.for_RenderOutcomeContract;

/// <summary>Checks outcome evidence without rewriting the plan, diagnostics, output or acceptance.</summary>
public static class RenderOutcomeContract
{
    /// <summary>
    /// Finds contract violations using an explicit reviewed code/reason safety table.
    /// Safety errors stay plan-wide; each other generation error requires exactly one owner refusal reason.
    /// Strict degradation promotions are not generation errors.
    /// </summary>
    /// <param name="plan">The original plan under verification.</param>
    /// <param name="safetyCases">Exact reviewed code/reason pairs for plan-wide safety errors, not derived from observed errors.</param>
    /// <returns>Deterministic violation descriptions; empty means the contract is satisfied.</returns>
    public static ImmutableArray<string> Problems(ArtifactRenderPlan plan, ImmutableArray<RenderOutcomeSafetyCase> safetyCases)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var problems = new List<string>();
        if (plan.Inventory is not { } inventory) return ["Missing semantic inventory."];
        CheckDiagnostics(plan, safetyCases, problems);
        CheckConstructs(plan, inventory, safetyCases, problems);
        CheckOmissions(plan, inventory, problems);
        return [.. problems.Order(StringComparer.Ordinal)];
    }

    static void CheckDiagnostics(ArtifactRenderPlan plan, ImmutableArray<RenderOutcomeSafetyCase> safetyCases, List<string> problems)
    {
        foreach (var diagnostic in plan.Diagnostics) CheckDiagnostic(plan, diagnostic, safetyCases, problems);
        if (plan.Strict && plan.Diagnostics.Any(diagnostic => IsUnpromoted(plan, diagnostic)))
            problems.Add("Strict degradation was not promoted.");
    }

    static void CheckDiagnostic(ArtifactRenderPlan plan, ArtifactRenderDiagnostic diagnostic, ImmutableArray<RenderOutcomeSafetyCase> safetyCases, List<string> problems)
    {
        var degradation = IsRecorded(plan, diagnostic);
        if (diagnostic.Code.StartsWith("STAGE-DEGRADE-", StringComparison.Ordinal) && !degradation)
            problems.Add($"Unrecorded degradation: {diagnostic.Code}.");
        if (diagnostic.Severity != ArtifactRenderDiagnosticSeverity.Error) return;
        if (plan.Strict && degradation) return;
        if (IsSafety(diagnostic, safetyCases)) return;
        var count = plan.Inventory.Constructs.SelectMany(construct => construct.RefusalReasons).Count(reason => reason == diagnostic);
        if (count == 0)
            problems.Add($"Missing refusal evidence: {diagnostic.Code}.");
        else if (count > 1)
            problems.Add($"Duplicate refusal evidence: {diagnostic.Code} ({count.ToString(CultureInfo.InvariantCulture)} occurrences).");
    }

    static bool IsUnpromoted(ArtifactRenderPlan plan, ArtifactRenderDiagnostic diagnostic) =>
        diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Warning && IsRecorded(plan, diagnostic);

    static bool IsRecorded(ArtifactRenderPlan plan, ArtifactRenderDiagnostic diagnostic) =>
        plan.Degradations.Concat(plan.PlanEvidence).Any(gap => gap.Diagnostic == diagnostic with { Severity = ArtifactRenderDiagnosticSeverity.Warning });

    static void CheckConstructs(ArtifactRenderPlan plan, ArtifactRenderInventory inventory, ImmutableArray<RenderOutcomeSafetyCase> safetyCases, List<string> problems)
    {
        foreach (var construct in inventory.Constructs)
        {
            foreach (var reason in construct.RefusalReasons)
            {
                if (reason.Severity != ArtifactRenderDiagnosticSeverity.Error || !plan.Diagnostics.Contains(reason))
                    problems.Add($"Refusal evidence is not an emitted error: {reason.Code}.");
                else if (IsSafety(reason, safetyCases))
                    problems.Add($"Safety refusal attributed to an owner: {reason.Code}.");
            }
            if (construct.Degradations.Any(gap => gap.PlaceholderKind != ArtifactRenderPlaceholderKind.GraphProvenOmittedLeaf) &&
                !plan.Artifacts.Any(artifact => artifact.Sources.Contains(construct.Identity)))
            {
                problems.Add($"Missing retained placeholder: {construct.Identity}.");
            }
        }
    }

    // Every omission of a selected construct, including each owner a cascade reaches, must be reported by its inventory entry.
    static void CheckOmissions(ArtifactRenderPlan plan, ArtifactRenderInventory inventory, List<string> problems)
    {
        foreach (var refusal in plan.Refusals)
        {
            if (inventory.Constructs.FirstOrDefault(construct => construct.Identity == refusal.Artifact) is not { } construct) continue;
            var reported = construct.RefusalReasons.Select(reason => reason.Code)
                .Concat(construct.Degradations.Select(gap => gap.Evidence.Diagnostic.Code)).ToHashSet(StringComparer.Ordinal);
            foreach (var code in refusal.Codes.Where(code => !reported.Contains(code)))
                problems.Add($"Unreported omission: {refusal.Artifact}: {code}.");
        }
    }

    static bool IsSafety(ArtifactRenderDiagnostic diagnostic, ImmutableArray<RenderOutcomeSafetyCase> safetyCases) =>
        safetyCases.Any(safety => Enum.IsDefined(safety.Category) && safety.Code == diagnostic.Code && safety.Message == diagnostic.Message);
}
