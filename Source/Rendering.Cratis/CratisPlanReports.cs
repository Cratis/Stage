// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis;

static class CratisPlanReports
{
    internal static ArtifactRenderPlan Finalize(
        ArtifactRenderRequest request,
        ArtifactRenderPlan plan,
        CratisRenderingOptions options,
        IReadOnlyDictionary<SemanticId, ImmutableArray<SemanticId>>? omissionCauses = null)
    {
        var hasIdentities = request.IdentityCatalog is not null || (!request.SemanticIdentities.IsDefault && request.SemanticIdentities.Any(assignment => assignment is not null));
        if (!plan.CanPublishArtifacts) return hasIdentities ? WithRefusedInventory(request, plan, options, omissionCauses) : plan;
        if (!hasIdentities) return WithUnsupported(request, plan);
        if (!plan.ImplementationGaps.IsEmpty && plan.Degradations.IsEmpty) return WithUnsupported(request, plan);
        plan = plan.WithInventory(CratisSemanticInventory.Create(request, plan, options, omissionCauses));
        var context = new ArtifactRenderReportContext(plan.InputVersions!, Support(plan), [new(request.Profile.Renderer, request.Profile.RendererVersion)]);
        var reports = ArtifactRenderReports.Create(plan, context);
        var placedReports = ServiceLayout.Apply(request.Profile, [reports.Completeness, reports.Unsupported]);
        var original = plan.WithAcceptance(plan.Degradations);
        return ArtifactRenderPlan.Create(request, [.. plan.Artifacts, .. placedReports], original.Diagnostics, plan.ImplementationGaps, plan.Refusals, plan.RequiredRemovals)
            .WithInventory(plan.Inventory!).WithPlanEvidence(plan.PlanEvidence).WithAcceptance(plan.Degradations, plan.Strict)
            .WithInlineCodeFingerprint(plan.InlineCodeFingerprint);
    }

    static ArtifactRenderPlan WithRefusedInventory(
        ArtifactRenderRequest request,
        ArtifactRenderPlan plan,
        CratisRenderingOptions options,
        IReadOnlyDictionary<SemanticId, ImmutableArray<SemanticId>>? omissionCauses)
    {
        try
        {
            return plan.WithInventory(CratisSemanticInventory.Create(request, plan, options, omissionCauses));
        }
        catch (Exception exception) when (exception is UnsupportedSemanticRendering or InvalidArtifactRenderContract)
        {
            // A model that failed indexing or address validation may not have a trustworthy inventory.
            return plan;
        }
    }

    static ArtifactRenderPlan WithUnsupported(ArtifactRenderRequest request, ArtifactRenderPlan plan)
    {
        if (plan.Exclusions.IsEmpty) return plan;
        var report = ServiceLayout.Apply(request.Profile, [ArtifactRenderReports.CreateUnsupported(plan)]);
        var original = plan.WithAcceptance(plan.Degradations);
        return ArtifactRenderPlan.Create(request, [.. plan.Artifacts, .. report], original.Diagnostics, plan.ImplementationGaps, plan.Refusals, plan.RequiredRemovals)
            .WithPlanEvidence(plan.PlanEvidence).WithAcceptance(plan.Degradations, plan.Strict)
            .WithInlineCodeFingerprint(plan.InlineCodeFingerprint);
    }

    // An input inside the declared range gets the additive v2 provenance; every other report keeps the exact v1 shape.
    static ArtifactRenderAuditedSupport Support(ArtifactRenderPlan plan)
    {
        if (!plan.PlanEvidence.Any(gap => gap.Diagnostic.Code == ArtifactRenderDegradationCodes.NewerEsmWithinDeclaredRange)) return new([plan.InputVersions!]);
        var descriptor = CratisEsmSupport.Descriptor;
        return new([.. descriptor.Audited.Select(pair => new ArtifactRenderVersionPair(pair.Language, pair.Semantics))])
        {
            DeclaredRange = new(new(LanguageVersion.V32, descriptor.Accepts.Minimum), descriptor.Accepts.ExclusiveMajor)
        };
    }
}
