// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Scene;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Refuses each ESM v5–v10 construct the Cratis planner does not render yet, before any artifact is planned.
/// </summary>
/// <remarks>
/// Admitting a version by number never admits its constructs: a selected slice that uses one refuses the
/// whole plan with a diagnostic naming the construct, rather than rendering without it. A model that uses
/// none of them renders exactly as an earlier version would.
/// </remarks>
internal static class SemanticVersionFeatureAdmission
{
    /// <summary>
    /// Finds every unrendered v5–v10 construct in the selected scope.
    /// </summary>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="slices">The selected slices.</param>
    /// <returns>One blocking diagnostic per construct, in model order.</returns>
    public static ImmutableArray<ArtifactRenderDiagnostic> Verify(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices)
    {
        var features = slices.Select(located => located.Slice).SelectMany(slice =>
            SemanticVersionFeatures.InSlice(slice).Except(SemanticVersionFeatures.ReducerFiltersInSlice(slice))
                .Except(SemanticVersionFeatures.AutomationSlices(slice)).Except(SemanticVersionFeatures.EventReactionsInSlice(slice))
                .Except(SemanticVersionFeatures.StandaloneReactionBodiesInSlice(slice))
                .Except(SemanticTranslationAdmission.AdmittedFeatures(slice, context))
                .Except(SemanticOccurrenceAdmission.ReplacedFeatures(slice))
                .Except(SemanticVersionFeatures.ReactionIdentitiesInSlice(slice)).Except(SemanticVersionFeatures.ReactionFiltersInSlice(slice))
                .Concat(SemanticOccurrenceAdmission.RefusalsInSlice(slice, context))
                .Concat(SemanticVersionFeatures.EventReferences(slice, context.Events))
                .Where(feature => feature.Kind != "event" || feature.Code is not (SemanticVersionFeatures.PublicEvents or SemanticVersionFeatures.ForeignEvents) || !SemanticTranslationAdmission.AdmitsEvent(feature.Artifact, slice, context))
                .Concat(SemanticVersionFeatures.CompositeKeysInSlice(slice))
                .Concat(SemanticVersionFeatures.ProjectionProductsInSlice(slice, context))
                .Concat(SemanticVersionFeatures.UpdateOnlyProjectionsInSlice(slice))
                .Concat(SemanticVersionFeatures.ReactionBatchesInSlice(context.Application, slice))
                .Concat(slice.Commands.SelectMany(command => SemanticVersionFeatures.InCommand(command).Except(SemanticVersionFeatures.RoutesInCommand(command))
                    .Concat(SemanticVersionFeatures.DefaultStreamIdsInCommand(command, context.Application))
                    .Concat(SemanticVersionFeatures.UnsupportedGenerated(command, context.Application.Concepts))))
                .Concat(slice.Kind == SemanticSliceKind.Translate ? [] : slice.Specifications.SelectMany(specification => SpecificationFeatures(specification, context))));

        // A scoped render also emits sibling constraints that govern its produced events.
        features = features.Concat(SemanticVersionFeatures.EventReferences(
            SemanticCratisAdmission.SelectedConstraints(context, slices).Select(selected => selected.Constraint), context.Events)).Distinct();

        // Application triggers belong to no slice; only an application render would otherwise drop them.
        if (context.Request.Scope.Kind == ArtifactRenderScopeKind.Application)
        {
            features = SemanticVersionFeatures.InApplication(context.Application).Except(SemanticVersionFeatures.RoutesInApplication(context.Application))
                .Except(context.DeniedValidationFeatures)
                .Except(SemanticOccurrenceAdmission.AdmittedTriggers(context)).Concat(features);
        }

        var referencing = ReferencingSlices(context, slices);
        return [.. features.Where(feature => !AdmittedCommandHandler(feature, context)).Distinct()
            .Select(feature => Diagnostic(feature, context))
            .Select(diagnostic => referencing.TryGetValue(diagnostic.Artifact, out var owners) && diagnostic.ReferencingSlices.IsEmpty && context.Events.ContainsKey(diagnostic.Artifact)
                ? diagnostic with { ReferencingSlices = [.. owners] }
                : diagnostic)
            .Concat(slices.SelectMany(located => SemanticReactionBodyRendering.ReturnDiagnostics(located, context)))];
    }

    /// <summary>
    /// Checks for screen-dialog semantics the pinned Scene renderer cannot preserve.
    /// </summary>
    /// <param name="context">The render context.</param>
    /// <param name="slices">The slices selected for semantic rendering.</param>
    /// <param name="userInterface">The slices selected for the frontend, if rendered.</param>
    /// <param name="partitioned">Whether the authored Scene is partitioned by slice.</param>
    /// <returns>Blocking diagnostics attributed to the originating screens.</returns>
    public static IEnumerable<ArtifactRenderDiagnostic> VerifyScreenDialogs(
        SemanticApplicationContext context,
        IReadOnlyList<LocatedSemanticSlice> slices,
        IReadOnlyList<LocatedSemanticSlice>? userInterface,
        bool partitioned)
    {
        if (context.Request.Model.SemanticVersion.Major < SemanticVersion.V84.Major) return [];

        // An unpartitioned authored Scene is carried whole, including screens outside a scoped render.
        var wholeScene = userInterface is not null && !partitioned && context.Request.Profile.Inputs.Any(input =>
            input.Name == $"{CratisArtifactRenderProfileAdmission.ProjectInputPrefix}{SceneCompositionInput.RelativePath}");
        var screenSlices = wholeScene ? context.AllSlices : userInterface ?? slices;
        return SemanticVersionFeatures.ScreenDialogsInSlices(context.Application, screenSlices.Select(located => located.Slice))
            .Select(feature => Diagnostic(feature, context));
    }

    internal static ArtifactRenderDiagnostic HandlerDiagnostic(SemanticVersionFeature feature, SemanticApplicationContext context) => Diagnostic(feature, context);

    static IEnumerable<SemanticVersionFeature> SpecificationFeatures(SemanticSpecification specification, SemanticApplicationContext context)
    {
        var features = SemanticVersionFeatures.InSpecification(specification).Except(SemanticVersionFeatures.RoutesInSpecification(specification));
        return SemanticSpecificationAdmission.CanRenderLiveCalendarQuery(specification, context) ||
            SemanticSpecificationAdmission.CanRenderClockedViewQuery(specification, context)
            ? features.Where(feature => feature.Code != SemanticVersionFeatures.Automation)
            : features;
    }

    // Maps each event to the selected slices that declare or reference it, so an event diagnostic can be attributed.
    static Dictionary<SemanticId, List<SemanticId>> ReferencingSlices(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices)
    {
        var owners = new Dictionary<SemanticId, List<SemanticId>>();
        void Add(SemanticId @event, SemanticId slice)
        {
            if (!owners.TryGetValue(@event, out var list)) owners[@event] = list = [];
            if (!list.Contains(slice)) list.Add(slice);
        }

        foreach (var located in slices)
        {
            var slice = located.Slice;
            foreach (var feature in SemanticVersionFeatures.InSlice(slice).Concat(SemanticVersionFeatures.EventReferences(slice, context.Events)).Where(feature => feature.Kind == "event"))
            {
                Add(feature.Artifact, slice.Id);
            }
        }

        foreach (var (slice, constraint) in SemanticCratisAdmission.SelectedConstraints(context, slices))
        {
            foreach (var feature in SemanticVersionFeatures.EventReferences([constraint], context.Events))
            {
                Add(feature.Artifact, slice.Id);
            }
        }

        return owners;
    }

    static ArtifactRenderDiagnostic Diagnostic(SemanticVersionFeature feature, SemanticApplicationContext context)
    {
        var original = new ArtifactRenderDiagnostic(feature.Code, ArtifactRenderDiagnosticSeverity.Error, feature.Message, feature.Artifact);
        if (feature.Code != SemanticVersionFeatures.PendingCommandHandler) return original;
        if (!context.Commands.TryGetValue(feature.Artifact, out var command)) return original;
        if (SemanticCommandHandlerAdmission.Classify(command, context.Request) is { Kind: SemanticCommandHandlerAdmission.HandlerKind.Foreign, Requirement: { } requirement } &&
            SemanticImplementationBodySelector.LanguageDiagnostic(requirement, command.Id, $"Command handler for '{command.Name}'") is { } language)
        {
            return language;
        }

        var shape = SemanticCommandHandlerShape.Describe(command, context, includeAlternative: true);
        return original with { Message = $"{feature.Message} {BodyDiagnostics.DescribedCommandHandler} {shape}".ReplaceLineEndings(" ") };
    }

    // Render-only: the execution runtime still sees PendingCommandHandler as unsupported.
    static bool AdmittedCommandHandler(SemanticVersionFeature feature, SemanticApplicationContext context)
    {
        if (feature.Code != SemanticVersionFeatures.PendingCommandHandler || !context.Commands.TryGetValue(feature.Artifact, out var command)) return false;
        var classification = SemanticCommandHandlerAdmission.Classify(command, context.Request);
        return classification.Kind == SemanticCommandHandlerAdmission.HandlerKind.CSharp || SemanticCommandHandlerAdmission.CanDegrade(command, context, classification);
    }
}
