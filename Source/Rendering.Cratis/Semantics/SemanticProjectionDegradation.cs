// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Finds projections that can be omitted without changing an executable reader's behavior.</summary>
/// <param name="context">The complete indexed application.</param>
internal sealed class SemanticProjectionDegradation(SemanticApplicationContext context)
{
    readonly Lazy<ILookup<SemanticId, SemanticId>?> _readers = new(() => Readers(context));

    internal static ArtifactRenderDegradation Warning(SemanticProjection projection, ArtifactRenderDiagnostic rejection) => new(
        new(
            ArtifactRenderDegradationCodes.UnsupportedConstruct,
            ArtifactRenderDiagnosticSeverity.Warning,
            $"Projection '{projection.Name}' is not implemented ({rejection.Code}): {rejection.Message} Previously stored rows will no longer be updated by this projection.",
            projection.Id),
        $"Supply a projection the Cratis target can render for '{projection.Name}'.");

    internal bool CanStrip(SemanticProjection projection, out HashSet<SemanticId> specifications)
    {
        specifications = [];
        if (_readers.Value is not { } readers) return false;

        var visited = new HashSet<SemanticId> { projection.Id, projection.ReadModel };
        var pending = new Queue<SemanticId>([projection.Id, projection.ReadModel]);
        while (pending.TryDequeue(out var owner))
        {
            foreach (var reader in readers[owner].Where(visited.Add))
            {
                if (context.Specifications.ContainsKey(reader))
                {
                    specifications.Add(reader);
                }
                else if (!context.Queries.TryGetValue(reader, out var query) || query.ReadModel != projection.ReadModel || query.Narrowing is not null)
                {
                    return false;
                }

                pending.Enqueue(reader);
            }
        }

        return true;
    }

    static ILookup<SemanticId, SemanticId>? Readers(SemanticApplicationContext context)
    {
        // Do not infer a body's runtime reads from ESM references or inspect source text to prove absence.
        if (context.Application.Policies.Any(policy => SemanticCratisAdmission.HasOpaque(policy.Condition)) ||
            HasOpaqueAttachments(context))
        {
            return null;
        }

        var index = new SemanticDependencyIndex(context);
        if (!index.IsSemanticGraphComplete) return null;

        // Containment is not a read. A screen binding keeps the M11 endpoint contract.
        return index.Edges.Where(edge => !IsContainmentOrScreenBinding(context, edge))
            .ToLookup(edge => edge.Dependency, edge => edge.Dependent);
    }

    static bool HasOpaqueAttachments(SemanticApplicationContext context) =>
        !context.Request.ImplementationRequirements.IsDefaultOrEmpty && context.Request.ImplementationRequirements.Any(requirement =>
            requirement is null || (requirement.AttachmentResolution != SemanticAttachmentResolution.Pending &&
                SemanticImplementationBodySelector.Select(requirement).Outcome != SemanticImplementationBodySelector.SelectionOutcome.NotInTargetLanguage));

    static bool IsContainmentOrScreenBinding(SemanticApplicationContext context, SemanticDependencyEdge edge) =>
        string.Equals(edge.Member, "SemanticSlice.declarations", StringComparison.Ordinal) ||
        ((string.Equals(edge.Member, "SemanticScreenData.Query", StringComparison.Ordinal) ||
            string.Equals(edge.Member, "SemanticScreenProvision.Query", StringComparison.Ordinal)) && context.Queries.ContainsKey(edge.Dependency)) ||
        string.Equals(edge.Member, "SemanticScreenTitleBinding.Property", StringComparison.Ordinal);
}
