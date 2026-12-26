// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Publishing;
using ScenePackage = Cratis.Scene.Model.Packages.ScenePackage;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Describes the parts of an admitted model that Stage does not run.
/// </summary>
internal static class SemanticRefusals
{
    const string ImplementationCodes = "STAGE-IMPL-";

    /// <summary>
    /// Describes the parts that are refused without blocking the rest of the model.
    /// </summary>
    /// <param name="loaded">The loaded model.</param>
    /// <param name="admission">The admission of the model.</param>
    /// <param name="scene">The scene the model renders, or <see langword="null"/> to leave layouts out.</param>
    /// <param name="approvedPackages">The packages the application approved, or <see langword="null"/> for none.</param>
    /// <returns>The refused artifacts, then the specifications left out while loading, then the layouts; empty when there are none.</returns>
    internal static IReadOnlyList<StageUnsupportedPart> Describe(LoadedSemanticModel loaded, SemanticRuntimeAdmission admission, SceneApplication? scene = null, IEnumerable<ScenePackage>? approvedPackages = null)
    {
        var blocking = admission.Blocking.ToHashSet();
        SemanticAdmissionEntry[] refused = [.. admission.Entries.Where(entry => entry.Status == "unsupported" && !blocking.Contains(entry))];
        var bodyWorkflows = refused.Where(entry => entry.Kind == "workflow" && NeedsWorker(entry)).Select(entry => entry.Artifact).ToHashSet(StringComparer.Ordinal);

        return
        [
            .. refused.Select(entry => new StageUnsupportedPart(entry.Kind, entry.Artifact, entry.Capability!, entry.Details!)
            {
                Name = NameOf(loaded.Plan, entry),
                MayRunWhenPublished = MayRunWithBodies(loaded.Plan, entry, bodyWorkflows)
            }),
            .. loaded.RefusedSpecifications.Select(specification => new StageUnsupportedPart(
                "specification",
                specification.Id.ToString(),
                "Specification",
                string.Join(' ', specification.Diagnostics.Select(diagnostic => $"{diagnostic.Code}: {diagnostic.Message}")))
            {
                Name = specification.Origin?.Effective.Name
            }),
            .. UndrawnLayoutParts(scene, approvedPackages)
        ];
    }

    static string? NameOf(SemanticExecutionPlan plan, SemanticAdmissionEntry entry)
    {
        // Admission identifies these by name.
        if (string.Equals(entry.Kind, "stateMachine", StringComparison.Ordinal) || string.Equals(entry.Kind, "workflow", StringComparison.Ordinal)) return entry.Artifact;

        return SemanticId.TryParse(entry.Artifact, out var id) ? entry.Kind switch
        {
            "command" => plan.Commands.GetValueOrDefault(id)?.Name,
            "event" => plan.Events.GetValueOrDefault(id)?.Name,
            "projection" => plan.Projections.GetValueOrDefault(id)?.Name,
            "readModel" => plan.ReadModels.GetValueOrDefault(id)?.Name,
            "query" => plan.Queries.GetValueOrDefault(id)?.Name ?? plan.Model.Application.GraphQueries.FirstOrDefault(query => query.Id == id)?.Name,
            "reaction" => plan.Reactions.FirstOrDefault(reaction => reaction.Id == id)?.Name,
            "specification" => plan.Specifications.GetValueOrDefault(id)?.Name,
            "trigger" => plan.Model.Application.Triggers.FirstOrDefault(trigger => trigger.Id == id)?.Name,
            _ => null
        } : null;
    }

    // An export has no body worker, so it refuses every implementation body. The published host starts the worker and may admit
    // the same body. This can say that a part may run when it never does, but not that a part will not run when the host runs it.
    static bool MayRunWithBodies(SemanticExecutionPlan plan, SemanticAdmissionEntry entry, HashSet<string> bodyWorkflows) => entry.Kind switch
    {
        "specification" => false,
        "workflow" => bodyWorkflows.Contains(entry.Artifact),
        "stateMachine" => NeedsWorker(entry) || StartsAny(plan, entry.Artifact, bodyWorkflows),

        // A graph query is refused with one reason, whether or not a body could compute the read models it depends on.
        "query" when entry.Capability == nameof(SemanticExecutionCapability.Authorization) => true,
        _ => entry.Details!.StartsWith(ImplementationCodes, StringComparison.Ordinal)
    };

    static bool NeedsWorker(SemanticAdmissionEntry entry) => entry.Details!.Contains(BodyDiagnostics.WorkerFailed, StringComparison.Ordinal);

    // A machine is refused for starting a refused workflow, without repeating why the workflow is refused.
    static bool StartsAny(SemanticExecutionPlan plan, string machineName, HashSet<string> workflows) =>
        plan.Model.Application.StateMachines
            .Where(machine => machine.Name == machineName)
            .SelectMany(machine => machine.States)
            .SelectMany(state => state.Entering)
            .Any(entry => entry.Kind == SemanticStateEntryKind.StartWorkflow && entry.Workflow is { } workflow && workflows.Contains(workflow));

    // A layout the frontend's fallback cannot draw in full hides screens in it, while the model itself still runs.
    // An export does not know the packages the host approves, and one of them may draw the layout.
    static IEnumerable<StageUnsupportedPart> UndrawnLayoutParts(SceneApplication? scene, IEnumerable<ScenePackage>? approvedPackages) => scene is null
        ? []
        : UndrawnLayouts.In(JsonSerializer.SerializeToElement(scene, StageSceneJson.Options), approvedPackages)
            .Select(layout => new StageUnsupportedPart("layout", layout.Name, "Layout", $"{UndrawnLayouts.DiagnosticCode}: {layout.Message}")
            {
                Name = layout.Name,
                MayRunWhenPublished = true
            });
}
