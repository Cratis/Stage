// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Lifecycles;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Realization;
using Cratis.Stage.Rendering.Cratis.Scaffolding;
using Cratis.Stage.Rendering.Cratis.Scene;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics.Constraints;
using Cratis.Stage.Rendering.Cratis.Semantics.Graphs;
using Cratis.Stage.Rendering.Cratis.Semantics.Lifecycles;
using Cratis.Stage.Rendering.Cratis.Semantics.Policies;
using Cratis.Stage.Rendering.Cratis.Semantics.Validation;
using UndrawnLayouts = Cratis.Stage.Contracts.Scene.UndrawnLayouts;

namespace Cratis.Stage.Rendering.Cratis;

/// <summary>
/// Plans deterministic Cratis application artifacts directly from the Screenplay executable semantic model.
/// </summary>
public sealed class CratisArtifactRenderPlanner : IArtifactRenderPlanner
{
    /// <summary>
    /// The stable target identity.
    /// </summary>
    public const string Target = CratisRendering.TargetId;

    /// <summary>
    /// The stable renderer identity.
    /// </summary>
    public const string Renderer = CratisRendering.RendererId;

    /// <summary>
    /// The exact renderer implementation version.
    /// </summary>
    public const string RendererVersion = CratisRendering.RendererVersion;

    static readonly JsonSerializerOptions _indentedSceneJson = new() { WriteIndented = true, NewLine = "\n" };

    /// <summary>
    /// Gets the exact supported Cratis integration target version.
    /// </summary>
    public static string TargetVersion => CratisRendering.TargetVersion;

    /// <inheritdoc/>
    public ArtifactRenderPlan Plan(ArtifactRenderRequest request)
    {
        // Admission classifies on the received document, so it must identify the model that is rendered.
        if (request.ReceivedDocument is { } received && received.Model.Revision != request.Model.Revision)
        {
            throw new InvalidArtifactRenderContract("A received document must carry the model it was projected to.");
        }

        var plan = PlanCore(request, out var omissionAttempt);
        var warnings = ReleaseBaselineWarnings.For(request);

        plan = warnings.IsEmpty ? plan : CratisPlanDiagnosticReconstruction.Append(request, plan, warnings);
        if (!CratisArtifactRenderProfileAdmission.Matches(request, out var options, out _)) return plan;

        plan = FinalizeOmission(request, plan, options, omissionAttempt);
        return request.Scope.Kind != ArtifactRenderScopeKind.Application && plan.CanPublishArtifacts
            ? plan.WithPublicationWatchPaths(LocalizationCatalogs.ScopedSourcePaths(request))
            : plan;
    }

    // Only binding and support gaps may be rendered around. Rejected inline code covers failed placement authentication and
    // structural containment, so it stays a safety error that refuses the whole render. An unsupported variant is owner-scoped only
    // when it names its owner, as in admission; unowned refusals such as authenticated reaction bodies refuse the whole render.
    internal static bool IsOwnerScoped(Exception exception) =>
        exception is UnsupportedSemanticRendering { OwnerScoped: true } or InvalidTypedContext or CSharpImportRejected or InvalidGeneratedIdentifier;

    static ArtifactRenderPlan PlanCore(ArtifactRenderRequest request, out OwnerOmissionAttempt? omissionAttempt)
    {
        omissionAttempt = null;
        if (!CratisArtifactRenderProfileAdmission.Matches(request, out var options, out var mismatch))
        {
            // Without exact profile options, later admission gates have no target to reason about.
            return ArtifactRenderPlan.Create(
                request,
                [],
                [Error(
                    "STAGE-CRATIS-001",
                    $"The artifact render profile is not the exact package-owned Cratis profile. {mismatch}",
                    request.Model.Application.Id)]);
        }

        var diagnostics = new List<ArtifactRenderDiagnostic>();
        try
        {
            var result = PlanAdmitted(request, options, diagnostics);
            omissionAttempt = result.Attempt;
            return result.Plan;
        }
        catch (InvalidScreenDataFilter exception)
        {
            diagnostics.Add(Error(InvalidScreenDataFilter.Code, exception.Message, exception.Screen));
        }
        catch (Exception exception) when (RenderFailure(exception, request.Model.Application.Id) is { } failure)
        {
            // A failure that names no owner still refuses the whole render.
            diagnostics.AddRange(failure);
        }

        return CreatePlan(request, [], diagnostics);
    }

    static (ArtifactRenderPlan Plan, OwnerOmissionAttempt? Attempt) PlanAdmitted(ArtifactRenderRequest request, CratisRenderingOptions options, List<ArtifactRenderDiagnostic> diagnostics, OwnerOmissionAttempt? attempt = null)
    {
        var artifacts = new List<PlannedArtifact>();
        var range = AdmitModel(request, options);
        if (!range.IsAdmitted) return (CreatePlan(request, [], [.. range.Diagnostics]), null);
        diagnostics.AddRange(range.Diagnostics);

        var context = new SemanticApplicationContext(request, options);
        context.ScopeFlatProjections();
        context.DegradeEventContextMappings([]);
        context.DenyUnsupportedValidations([]);
        var slices = context.SelectedSlices();
        if (!OriginContractsInput.TryRead(request.Profile, out var origins))
        {
            diagnostics.Add(SemanticOriginContracts.Error(context.Application.Id, "The origin contracts profile input is invalid. Supply a supported manifest and a matching relative project path."));
            return (ArtifactRenderPlan.Create(request, [], [.. diagnostics]), null);
        }
        if (!origins.IsEmpty)
        {
            var imported = SemanticOriginContracts.Match(context, origins, diagnostics);
            diagnostics.AddRange(SemanticImportedEventUses.Refused(context, slices, imported.Events));
            diagnostics.AddRange(SemanticImportedTypeUses.Refused(context, imported.Types, imported.Events));
            if (diagnostics.Exists(LocalizationCatalogs.BlocksRender))
            {
                return (ArtifactRenderPlan.Create(request, [], [.. diagnostics]), null);
            }
            context.ImportedEvents = imported.Events;
            context.ImportedSharedTypes = imported.Types;
        }
        var importedEvents = context.ImportedEvents;
        var importedSharedTypes = context.ImportedSharedTypes;
        diagnostics.AddRange(SemanticVersionFeatureAdmission.Verify(context, slices));
        var degradablePendingHandlers = slices.SelectMany(located => located.Slice.Commands)
            .Select(command => SemanticCommandHandlerAdmission.DegradablePendingRequirement(command, context))
            .OfType<SemanticImplementationRequirement>().Select(requirement => requirement.RequirementId).ToHashSet(StringComparer.Ordinal);
        diagnostics.AddRange(SemanticImplementationAdmission.Verify(request, degradablePendingHandlers));
        diagnostics.AddRange(SemanticTypedContextAdmission.Verify(request, out var descriptors));
        diagnostics.AddRange(SemanticEventLineageAdmission.Verify(request));

        // Dependent body checks must not dereference rejected sidecar entries. Keep their refusals,
        // but expose only unique requirements and admitted descriptors to those checks.
        var admittedRequest = request with
        {
            ImplementationRequirements = request.ImplementationRequirements.IsDefault ? [] :
                [.. request.ImplementationRequirements.Where(requirement => requirement is not null)
                    .GroupBy(requirement => requirement.RequirementId, StringComparer.Ordinal)
                    .Where(group => group.Count() == 1).Select(group => group.Single())],
            TypedContextDescriptors = descriptors
        };
        context = new SemanticApplicationContext(admittedRequest, options)
        {
            ImportedEvents = importedEvents,
            ImportedSharedTypes = importedSharedTypes,
            ImportedTypes = [.. origins.SelectMany(origin => origin.Manifest.TypeNames())]
        };
        context.ScopeFlatProjections();
        context.DegradeEventContextMappings(diagnostics);
        context.DegradeUnsupportedProjections(diagnostics);
        context.DenyUnsupportedValidations(diagnostics);

        var omission = OmissionFor(attempt);
        context.OmittedOwners = omission.Closure;
        slices = omission.Apply(context.SelectedSlices());
        SemanticCratisAdmission.Evaluate(context, slices, diagnostics);
        if (diagnostics.Exists(LocalizationCatalogs.BlocksRender)) return (ArtifactRenderPlan.Create(request, [], [.. diagnostics]), null);

        var lifecycleRefusals = SemanticLifecycleAdmission.Check(context);
        diagnostics.AddRange(lifecycleRefusals.Select(refusal => Error(refusal.Code, refusal.Message, refusal.Artifact.IsSet ? refusal.Artifact : context.Application.Id)));
        var lifecycleSpecifications = SemanticLifecycleSpecificationAdmission.Classify(context, lifecycleRefusals.IsEmpty);
        diagnostics.AddRange(lifecycleSpecifications.Where(example => example.Exclusion is not null)
            .SelectMany(example => SemanticLifecycleSpecificationAdmission.Warnings(context, example)));
        var nativeLifecycleSpecifications = lifecycleSpecifications.Where(example => example.Exclusion is null).ToArray();
        diagnostics.AddRange(GraphDiagnostics(request, context));
        var removals = SemanticCratisAdmission.AdmitReducerMigration(context, diagnostics);
        var selectedReducers = omission.Apply(SemanticReducerTypedContexts.Selected(context, slices))
            .Select(descriptor => (descriptor.RequirementId, descriptor.OperationId!.Value)).ToHashSet();
        foreach (var descriptor in omission.Apply(descriptors))
        {
            try
            {
                var wrapper = SemanticCommandBodyAdmission.RenderDescriptor(descriptor, context);
                if (descriptor.OperationId is { } operation && selectedReducers.Contains((descriptor.RequirementId, operation)))
                {
                    artifacts.Add(Artifact(wrapper));
                }
            }
            catch (Exception exception) when (exception is InvalidTypedContext or UnsupportedSemanticRendering && RenderFailure(exception, descriptor.OperationId!.Value) is { } failure)
            {
                if (exception is InvalidTypedContext && HasOmittableWrapperOwner(context, descriptor))
                {
                    OwnerFailed(context, diagnostics, failure);
                }
                else
                {
                    diagnostics.AddRange(failure);
                }
            }
        }

        ScreenPartitionsInput.TryRead(request.Profile, request.Model, out var partitions, out _);
        var userInterface = UserInterfaceSlices(request, context, slices, diagnostics) is { } interfaceSlices ? omission.Apply(interfaceSlices) : null;
        diagnostics.AddRange(SemanticVersionFeatureAdmission.VerifyScreenDialogs(context, slices, userInterface, partitions is not null));
        var sceneJson = AdmittedScene(request, partitions, userInterface, diagnostics);

        // The semantic model carries no screen, so the strings a screen uses are first known here.
        LocalizationCatalogs.ValidateScreens(context, ScreenPartitionsInput.Carried(sceneJson, partitions, slices), diagnostics);
        if (diagnostics.Exists(LocalizationCatalogs.BlocksRender)) return (ArtifactRenderPlan.Create(request, [], [.. diagnostics]), null);

        var evidence = OmissionEvidence(attempt);
        diagnostics.AddRange(evidence.Warnings);
        var refusals = SemanticRefusalScope.Degrade(context, diagnostics);
        if (PassFailed(diagnostics, refusals, attempt)) return FailedPass(request, options, new(context, diagnostics, removals), range, attempt);
        refusals = refusals.AddRange(evidence.Refusals);
        if (request.Scope.Kind == ArtifactRenderScopeKind.Application)
        {
            refusals = refusals.AddRange(RefusedGraphFixtures(context, diagnostics));
        }
        context.RefuseSpecifications([.. refusals.Select(refusal => refusal.Artifact)]);

        foreach (var descriptor in omission.Apply(SemanticValidationContextRuntime.Selected(context, slices)))
        {
            artifacts.Add(Artifact(SemanticValidationContextRuntime.RenderWrapper(context, descriptor)));
        }

        if (SemanticValidationContextRuntime.UsesCommandReceiptTime(context, slices))
        {
            artifacts.Add(Artifact(CommandReceiptTimeRendering.Render(context.RootNamespace, context.GeneratedTypes)));
        }

        if (UnimplementedOperationResponseRendering.IsRequired(context))
        {
            artifacts.Add(Artifact(UnimplementedOperationResponseRendering.Render(context)));
        }

        var queryCalendar = slices.SelectMany(located => located.Slice.Queries)
            .Any(query => !context.UnimplementedQueries.ContainsKey(query.Id) && SemanticQueryCalendarSupport.UsesContextClock(query));
        if (queryCalendar || slices.Any(slice => slice.Slice.Commands.Any(command => SemanticCommandClockSupport.ContextMember(command) is not null)))
        {
            artifacts.Add(Artifact(CommandCalendarRendering.Render(context.RootNamespace)));
        }
        if (queryCalendar)
        {
            artifacts.Add(Artifact(QueryCalendarRendering.Render(context.RootNamespace)));
        }

        if (slices.SelectMany(located => located.Slice.Commands).Any(SemanticCommandClockSupport.UsesValueOffset))
        {
            artifacts.Add(Artifact(SemanticClockValueOffsetRendering.Render(context)));
        }

        if (slices.SelectMany(located => located.Slice.Commands).Any(SemanticIdentityDetailSupport.Uses))
        {
            artifacts.Add(Artifact(SemanticIdentityDetailRendering.Render(context.RootNamespace)));
        }

        if (slices.SelectMany(located => located.Slice.Commands).Any(SemanticConditionArithmetic.Uses))
        {
            artifacts.Add(Artifact(SemanticConditionArithmeticRendering.Render(context)));
        }

        if (GeneratedTypeNames.UsesProtectedReads(slices.SelectMany(located => located.Slice.Commands)))
        {
            artifacts.Add(Artifact(SemanticProtectedReadAdmissionRenderer.Render(context, slices.SelectMany(located => located.Slice.Commands))));
        }

        if (CommandReadModeRendering.Render(context.Application) is { } readMode)
        {
            artifacts.Add(Artifact(readMode));
        }

        if (GeneratedTypeNames.UsesStreamIds(slices.Select(slice => slice.Slice)))
        {
            artifacts.Add(Artifact(StreamIdsRendering.Render(context.RootNamespace, context.GeneratedTypes)));
        }

        artifacts.AddRange(ContextRuntimeArtifacts(context, slices, selectedReducers.Count > 0));

        AddScaffold(request, context, artifacts, nativeLifecycleSpecifications.Length > 0);
        if (request.Scope.Kind == ArtifactRenderScopeKind.Application && ApplicationRealizationInput.From(request.Profile) is { } realization)
        {
            diagnostics.AddRange(RealizationDiagnostics.For(realization, context.Application.Id, SignedForwardedIdentityInput.IsCarriedBy(request.Profile)));
        }

        if (partitions is not null)
        {
            artifacts.AddRange(ScreenPartitionsInput.Render(partitions, slices));
            foreach (var slice in slices.Where(slice => !partitions.Entries.Exists(entry => entry.Owner == slice.Slice.Id.ToString())))
            {
                diagnostics.Add(new("STAGE-SCREEN-005", ArtifactRenderDiagnosticSeverity.Information, "This slice declares no authored screen; no slice-owned default UI fragment is emitted.", slice.Slice.Id));
            }

            if (userInterface is null)
            {
                diagnostics.Add(new("STAGE-SCREEN-006", ArtifactRenderDiagnosticSeverity.Information, "Application Scene aggregates are omitted from scoped plans; use application scope, or name the slices whose UI is present, to publish shared UI.", context.Application.Id));
            }
        }

        if (userInterface is not null)
        {
            diagnostics.AddRange(AddUserInterface(request, context, userInterface, sceneJson, artifacts));
        }

        var shared = request.Scope.Kind == ArtifactRenderScopeKind.Application
            ? (context.Application.Concepts, context.Application.Types)
            : SemanticSharedReferences.Collect(context, slices);
        if (context.EventContracts.Any)
        {
            AddEventContractCommon(context, shared, artifacts, diagnostics);
        }
        else
        {
            artifacts.AddRange(shared.Concepts.Where(concept => !context.ImportedSharedTypes.ContainsKey(concept.Id)).Select(_ => Artifact(SemanticCommonArtifactRenderer.Render(_, context))));
            artifacts.AddRange(shared.Types.Where(type => !context.ImportedSharedTypes.ContainsKey(type.Id)).Select(_ => Artifact(SemanticCommonArtifactRenderer.Render(_, context, useOriginTypes: true))));
        }

        foreach (var source in SemanticEventSourceArtifactRenderer.Selected(context, slices))
        {
            artifacts.Add(Artifact(SemanticEventSourceArtifactRenderer.Render(source, context)));
            if (SemanticEventSourceArtifactRenderer.RenderStreamIdParts(source, context) is { } parts) artifacts.Add(Artifact(parts));
        }

        if (SemanticPolicyNames.Operations(slices, context.Application.Policies).Count != 0 || SemanticPolicyNames.RehearsalOperations(context).Count != 0 || SemanticQueryNarrowingRendering.Narrowed(context, slices).Any() || ApprovalPoliciesRendered(request, context, lifecycleRefusals))
        {
            artifacts.AddRange(SemanticPolicyArtifactRenderer.Render(context, slices).Select(Artifact));
            artifacts.AddRange(SemanticPolicyArtifactRenderer.RenderOpaque(context, slices).Select(Artifact));
            artifacts.AddRange(SemanticQueryNarrowingRendering.Render(context, slices).Select(Artifact));
        }

        if (SemanticProvidedValueRendering.Render(context) is { } provided) artifacts.Add(Artifact(provided));
        artifacts.AddRange(SemanticAvailabilityRendering.Render(context).Select(Artifact));
        if (SemanticRoleDeclarationRendering.Render(context) is { } roles) artifacts.Add(Artifact(roles));
        artifacts.AddRange(SemanticEventSourceArtifactRenderer.Selected(context, slices).Select(source => SemanticEventSourceIdentityTypesRenderer.Render(source, context)).OfType<RenderedFile>().Select(Artifact));

        if (!RenderSlices(slices, context, artifacts, diagnostics)) return FailedPass(request, options, new(context, diagnostics, removals), range, attempt);

        if (request.Scope.Kind == ArtifactRenderScopeKind.Application)
        {
            artifacts.AddRange(LocalizationCatalogs.RenderApplication(context));
        }

        if (lifecycleRefusals.IsEmpty && request.Scope.Kind == ArtifactRenderScopeKind.Application)
        {
            artifacts.AddRange(SemanticLifecycleArtifactRenderer.Render(context).Select(Artifact));
            artifacts.AddRange(SemanticLifecycleSpecificationRenderer.Render(context, nativeLifecycleSpecifications).Select(Artifact));
            diagnostics.AddRange(context.Application.StateMachines.Where(machine => SemanticLifecycleStateResolution.Member(machine, context.ReadModels[machine.ReadModel]) is null).Select(machine => new ArtifactRenderDiagnostic(
                LifecycleCodes.RestartState,
                ArtifactRenderDiagnosticSeverity.Warning,
                $"State machine '{machine.Name}' resumes in its initial state after its grain is reactivated: Cratis.Choreography resolves the state of an event-sourced machine from the followed read model alone, and '{machine.Name}' declares no single required text member named State or Status (or the machine name, without a Lifecycle or StateMachine suffix, followed by State or Status) whose values are its state names; add one to resume from the followed read model.",
                context.Application.Id)));
        }

        if (request.Scope.Kind == ArtifactRenderScopeKind.Application && SemanticGraphAdmission.Declares(context.Application) && SemanticGraphAdmission.Check(context, ChronicleGraphSupport.PinnedClientAdmits).IsEmpty)
        {
            artifacts.AddRange(SemanticGraphArtifactRenderer.Render(context)
                .Concat(context.Application.GraphSpecifications.Where(specification => !SemanticCallerUserName.RefusesGraphFixture(context.Application, specification))
                    .Select(specification => SemanticGraphSpecificationRenderer.Render(specification, context)))
                .Select(Artifact));
        }

        artifacts.AddRange(SemanticCratisAdmission.SelectedConstraints(context, slices)
            .Select(_ => Artifact(SemanticConstraintArtifactRenderer.Render(_.Slice, _.Constraint, context))));
        diagnostics.AddRange(context.InlineDiagnostics);
        var plan = context.WithInlineInputs(CreatePlan(request, artifacts, diagnostics, refusals, removals));
        if (context.Degradations.Count > 0)
        {
            plan = plan.WithAcceptance([.. plan.Degradations, .. context.Degradations]);
        }
        var completed = CompletePass(plan, range, attempt);
        return completed.Plan.Diagnostics.Any(CratisArtifactPathConflicts.IsConflict)
            ? RenderAround(options, range, attempt, completed.Plan, () => RetryPathConflicts(request, options, new(context, [], removals), artifacts, completed.Plan))
            : completed;
    }

    static CratisEsmRangeVerdict AdmitModel(ArtifactRenderRequest request, CratisRenderingOptions options)
    {
        var range = CratisEsmRangeAdmission.Admit(request, options);
        var stateEntryBodies = StateEntryBodyAdmission.Refusals(request.Model.Application)
            .Select(refusal => Error(refusal.Code, refusal.Message, request.Model.Application.Id));
        return range with { Diagnostics = range.Diagnostics.AddRange(stateEntryBodies) };
    }

    // The concepts and types an own public event needs render into the contracts project; the Arc validators of those concepts stay in the application.
    static void AddEventContractCommon(
        SemanticApplicationContext context,
        (IReadOnlyList<SemanticConcept> Concepts, IReadOnlyList<SemanticCompositeType> Types) shared,
        List<PlannedArtifact> artifacts,
        List<ArtifactRenderDiagnostic> diagnostics)
    {
        var contracts = context.EventContracts;
        var blockers = contracts.Blockers(context).ToArray();
        foreach (var (@event, concept) in blockers)
        {
            diagnostics.Add(Error(
                SemanticVersionFeatures.PublicEvents,
                $"Public event '{@event.Name}' needs concept '{concept.Name}', which carries Arc metadata (NotAudited) the contracts project cannot reference.",
                @event.Id));
        }

        foreach (var concept in shared.Concepts.Where(concept => !context.ImportedSharedTypes.ContainsKey(concept.Id)))
        {
            var inContracts = blockers.Length == 0 && contracts.ContainsConcept(concept.Id);
            artifacts.Add(Artifact(SemanticCommonArtifactRenderer.Render(concept, context, placement: inContracts ? ConceptPlacement.Contracts : ConceptPlacement.Application)));
            if (inContracts && concept.Values.IsEmpty && !concept.Validations.IsEmpty)
            {
                artifacts.Add(Artifact(SemanticCommonArtifactRenderer.Render(concept, context, placement: ConceptPlacement.Validator)));
            }
        }

        artifacts.AddRange(shared.Types.Where(type => !context.ImportedSharedTypes.ContainsKey(type.Id)).Select(type =>
            Artifact(SemanticCommonArtifactRenderer.Render(type, context, placement: blockers.Length == 0 && contracts.ContainsType(type.Id) ? ConceptPlacement.Contracts : ConceptPlacement.Application, useOriginTypes: true))));
    }

    static (List<PlannedArtifact> Artifacts, ImmutableArray<ArtifactImplementationGap> Gaps) AddPerformerGaps(ArtifactRenderRequest request, IEnumerable<PlannedArtifact> artifacts, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var planned = artifacts.ToList();
        if (planned.Count == 0 || !diagnostics.Exists(diagnostic => diagnostic.Code == SemanticImplementationAdmission.PerformerGapCode)) return (planned, []);
        if (!CratisArtifactRenderProfileAdmission.Matches(request, out var options, out _)) return (planned, []);
        var gaps = PerformerGaps(new(request, options), planned, diagnostics);
        if (gaps.IsEmpty) return (planned, gaps);
        var entries = gaps.Select(gap => $"- Query requirement `{gap.RequirementId}` ({gap.Owner}): {string.Join(' ', gap.Hints)}");
        planned.Add(PlannedArtifact.CreateText(
            "STAGE-NOT-RUNNABLE.md",
            $"# Not fully runnable\n\nThis render contains unverified performer gaps. Calls to these queries throw NotImplementedException.\n\n{string.Join('\n', entries)}\n",
            [request.Model.Application.Id]));
        return (planned, gaps);
    }

    static ImmutableArray<ArtifactImplementationGap> PerformerGaps(SemanticApplicationContext context, List<PlannedArtifact> artifacts, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var gaps = ImmutableArray.CreateBuilder<ArtifactImplementationGap>();
        foreach (var diagnostic in diagnostics.Where(diagnostic => diagnostic.Code == SemanticImplementationAdmission.PerformerGapCode))
        {
            if (!context.Queries.TryGetValue(diagnostic.Artifact, out var query)) continue;

            // Policy artifacts also list the query as a source; only the slice artifact declares the performer method.
            var gap = artifacts
                .Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.Sources.Contains(diagnostic.Artifact))
                .Select(artifact => SemanticQueryContextRuntime.Gap(context, query, artifact, diagnostic.Message))
                .FirstOrDefault(candidate => candidate is not null);
            if (gap is not null) gaps.Add(gap);
        }
        return [.. gaps.OrderBy(gap => gap.RequirementId, StringComparer.Ordinal)];
    }

    // Graphs belong to the application: a scoped plan names the construct it leaves out instead of dropping it silently.
    static bool ApprovalPoliciesRendered(ArtifactRenderRequest request, SemanticApplicationContext context, ImmutableArray<LifecycleRefusal> lifecycleRefusals) =>
        lifecycleRefusals.IsEmpty && request.Scope.Kind == ArtifactRenderScopeKind.Application && SemanticWorkflowApprovalRenderer.Declares(context);

    static IEnumerable<ArtifactRenderRefusal> RefusedGraphFixtures(SemanticApplicationContext context, List<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var specification in context.Application.GraphSpecifications)
        {
            if (!SemanticCallerUserName.RefusesGraphFixture(context.Application, specification)) continue;

            var id = SemanticId.Create(SemanticKind.Specification, $"{context.Application.Id}/Graph/{specification.Owner}/{specification.Name}");
            diagnostics.Add(new(SemanticGraphAdmission.Specification, ArtifactRenderDiagnosticSeverity.Warning, SemanticCallerUserName.FixtureRefusal, id));
            yield return new(id, "specification", [SemanticGraphAdmission.Specification]);
        }
    }

    static ImmutableArray<ArtifactRenderDiagnostic> GraphDiagnostics(ArtifactRenderRequest request, SemanticApplicationContext context)
    {
        if (!SemanticGraphAdmission.Declares(context.Application)) return [];
        return request.Scope.Kind == ArtifactRenderScopeKind.Application
            ? SemanticGraphAdmission.Check(context, ChronicleGraphSupport.PinnedClientAdmits)
            : [new(SemanticGraphAdmission.ScopedOut, ArtifactRenderDiagnosticSeverity.Information, "The application declares graphs, graph projections or graph specifications, which render with the application scope only; this scoped plan renders none of them.", context.Application.Id)];
    }

    static void AddScaffold(
        ArtifactRenderRequest request,
        SemanticApplicationContext context,
        List<PlannedArtifact> artifacts,
        bool usesLifecycleSpecifications)
    {
        if (request.Scope.Kind != ArtifactRenderScopeKind.Application)
        {
            return;
        }

        var contractsFolder = context.EventContracts.Any && !context.EventContracts.Blockers(context).Any() ? context.ContractsFolder : null;
        artifacts.AddRange(CratisScaffoldArtifacts.Render(request.Profile, context.RootNamespace, [context.Application.Id], request.Model.Application.Name, SemanticLifecycleArtifactRenderer.HasEventTriggers(context), contractsFolder, SemanticGraphAdmission.Declares(context.Application), RehearsalAccessRendering.For(context), usesLifecycleSpecifications));
        if (contractsFolder is not null)
        {
            artifacts.Add(SemanticOriginContractsExport.Render(context));
        }
    }

    // The application's shared UI: the Scene composition, the module binding it to the generated Arc proxies, and the
    // document and module the emitted Stage runtime renders it from. An application plan composes it over every slice;
    // a scoped plan carrying the user interface input composes it over exactly the slices whose proxies are present,
    // so the bindings never import a proxy that has not been generated.
    static IReadOnlyList<ArtifactRenderDiagnostic> AddUserInterface(
        ArtifactRenderRequest request,
        SemanticApplicationContext context,
        IReadOnlyList<LocatedSemanticSlice> userInterface,
        string? sceneJson,
        List<PlannedArtifact> artifacts)
    {
        // A caller that authored screens carries its own composition in the profile. A caller that did not
        // gets one composed from the model here, so a generated application is usable without a hand-written
        // screen. Either way the binding module accompanies it, because it is what the payload refers to.
        var documentJson = sceneJson;
        if (!SceneCompositionInput.IsCarriedBy(request.Profile) && DefaultSceneComposition.Create(context, userInterface) is { } composed)
        {
            documentJson = CanonicalSceneJson.Serialize(composed);
        }

        if (documentJson is null)
        {
            return [];
        }

        // Every aggregate refers to a command by its key; authored references are resolved to it, and a reference or key
        // that cannot name exactly one command refuses the shared UI rather than bind it to another slice's command.
        var keys = SceneCommandKeys.Allocate(context);
        var refusals = SceneCommandReferences.Collisions(keys, context).ToList();
        if (refusals.Count == 0)
        {
            documentJson = SceneCommandReferences.Resolve(documentJson, keys, context, refusals);
        }

        if (refusals.Count > 0)
        {
            return [.. refusals];
        }

        // Keep profile and partition identity compact; indent only the published documents without reordering their members.
        using var document = JsonDocument.Parse(documentJson);
        artifacts.Add(PlannedArtifact.CreateText(SceneCompositionInput.RelativePath, JsonSerializer.Serialize(document.RootElement, _indentedSceneJson), [context.Application.Id]));
        artifacts.Add(PlannedArtifact.CreateText(
            SceneBindingsRenderer.RelativePath,
            SceneBindingsRenderer.Render(context, userInterface),
            [context.Application.Id]));
        var diagnostics = new List<ArtifactRenderDiagnostic>();
        using var runtimeScene = JsonDocument.Parse(StageSceneDocument.Render(documentJson, context, diagnostics));
        artifacts.Add(PlannedArtifact.CreateText(StageSceneDocument.RelativePath, JsonSerializer.Serialize(runtimeScene.RootElement, _indentedSceneJson), [context.Application.Id]));
        artifacts.Add(PlannedArtifact.CreateText(
            StageModuleRenderer.RelativePath,
            StageModuleRenderer.Render(context, userInterface),
            [context.Application.Id]));

        return
        [
            .. diagnostics,
            .. UnpopulatedItemForms.In(runtimeScene.RootElement, context.ReadModels.Values, context.Queries.Values, context.MemberNames.WireProperty)
                .Select(message => new ArtifactRenderDiagnostic(UnpopulatedItemForms.DiagnosticCode, ArtifactRenderDiagnosticSeverity.Warning, message, context.Application.Id)),
            .. UnpopulatedItemForms.MissingInputsIn(runtimeScene.RootElement, context.Commands.Values, keys.Keys, context.MemberNames.WireProperty)
                .Select(message => new ArtifactRenderDiagnostic(UnpopulatedItemForms.MissingInputDiagnosticCode, ArtifactRenderDiagnosticSeverity.Warning, message, context.Application.Id))
        ];
    }

    // Application plans carry the UI of every slice. A scoped plan carries shared UI only when the caller names the
    // slices whose UI is present; the plan's own slices are always among them, because this plan generates them.
    static IReadOnlyList<LocatedSemanticSlice>? UserInterfaceSlices(
        ArtifactRenderRequest request,
        SemanticApplicationContext context,
        IReadOnlyList<LocatedSemanticSlice> selected,
        List<ArtifactRenderDiagnostic> diagnostics)
    {
        if (request.Scope.Kind == ArtifactRenderScopeKind.Application)
        {
            return context.AllSlices;
        }

        if (!UserInterfaceInput.TryRead(request.Profile, out var present) || present is not { } named)
        {
            return null;
        }

        var known = context.AllSlices.Select(slice => slice.Slice.Id.ToString()).ToHashSet(StringComparer.Ordinal);
        foreach (var unknown in named.Where(identity => !known.Contains(identity)))
        {
            diagnostics.Add(Error("STAGE-SCREEN-007", $"The user interface input names '{unknown}', which is not a slice of this model.", context.Application.Id));
        }

        UserInterfaceDomainsInput.TryRead(request.Profile, out var domains);
        var elsewhere = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (domain, identities) in domains?.AsEnumerable() ?? [])
        {
            foreach (var identity in identities)
            {
                if (!known.Contains(identity))
                {
                    diagnostics.Add(Error("STAGE-SCREEN-007", $"The user interface domains input names '{identity}', which is not a slice of this model.", context.Application.Id));
                }

                elsewhere[identity] = domain;
            }
        }

        // A slice this plan generates is placed under the plan's own domain, wherever it was generated before.
        var own = selected.Select(slice => slice.Slice.Id.ToString()).ToHashSet(StringComparer.Ordinal);
        var included = named.Concat(own).Concat(elsewhere.Keys).ToHashSet(StringComparer.Ordinal);
        return [.. context.AllSlices
            .Where(slice => included.Contains(slice.Slice.Id.ToString()))
            .Select(slice => !own.Contains(slice.Slice.Id.ToString()) && elsewhere.TryGetValue(slice.Slice.Id.ToString(), out var domain)
                ? slice with { Path = [.. domain.Split('/', StringSplitOptions.RemoveEmptyEntries), .. slice.Path.Skip(context.Domain.Count)] }
                : slice)];
    }

    static string? AdmittedScene(ArtifactRenderRequest request, ScreenPartitionsInput.Catalog? partitions, IReadOnlyList<LocatedSemanticSlice>? userInterface, List<ArtifactRenderDiagnostic> diagnostics)
    {
        // Only plans that emit shared Scene artifacts admit the Scene; other scoped plans must not be refused for it.
        if (userInterface is null) return null;
        var scene = request.Profile.Inputs.SingleOrDefault(input => input.Name == $"cratis-scaffold:text:{SceneCompositionInput.RelativePath}");
        if (scene is null)
        {
            return null;
        }

        // Partitioned screens are composed from the slices whose UI is present; an unpartitioned Scene is the
        // caller's whole composition and is carried as authored.
        var sceneJson = partitions is null
            ? System.Text.Encoding.UTF8.GetString(scene.Bytes.AsSpan())
            : ScreenPartitionsInput.Compose(scene, partitions, userInterface.Select(slice => slice.Slice.Id.ToString()).ToHashSet(StringComparer.Ordinal));

        // Admission runs before rendering, even if another independent gate has already refused.
        var guardDiagnostics = SceneGuards.GuardAdmissionDiagnostics(sceneJson);
        if (guardDiagnostics.Count != 0)
        {
            // Preserve the existing action diagnostic when both surfaces are refused.
            var code = guardDiagnostics.Contains(UnsupportedGuardedScreenAction.DiagnosticCode)
                ? UnsupportedGuardedScreenAction.DiagnosticCode
                : UnsupportedGuardedInteraction.DiagnosticCode;
            var location = Screenplay.Diagnostics.SourceLocation.Start;
            Exception refusal = code == UnsupportedGuardedInteraction.DiagnosticCode
                ? new UnsupportedGuardedInteraction("scene.json", location)
                : new UnsupportedGuardedScreenAction("scene.json", location);
            diagnostics.Add(Error(code, refusal.Message, request.Model.Application.Id));
        }

        // The rest of the application renders; the layout is reported because the browser cannot show a screen everywhere in it.
        using var document = System.Text.Json.JsonDocument.Parse(sceneJson);
        CratisArtifactRenderProfileAdmission.TryGetApprovedPackages(request.Profile, out var approved, out _);
        diagnostics.AddRange(UndrawnLayouts.In(document.RootElement, approved?.Catalog).Select(layout =>
            new ArtifactRenderDiagnostic(UndrawnLayouts.DiagnosticCode, ArtifactRenderDiagnosticSeverity.Warning, layout.Message, request.Model.Application.Id)));

        return sceneJson;
    }

    static ArtifactRenderPlan CreatePlan(
        ArtifactRenderRequest request,
        IEnumerable<PlannedArtifact> artifacts,
        List<ArtifactRenderDiagnostic> diagnostics,
        ImmutableArray<ArtifactRenderRefusal> refusals = default,
        ImmutableArray<ArtifactRemoval> removals = default)
    {
        if (refusals.IsDefault) refusals = [];

        artifacts = artifacts.Concat(SemanticExclusionComments.For(request));
        var (planned, gaps) = AddPerformerGaps(request, artifacts, diagnostics);

        // Successful diagnostics (and their digests) are unchanged. The contract owns sorting.
        if (diagnostics.Exists(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error))
        {
            diagnostics = [.. diagnostics.DistinctBy(diagnostic => (diagnostic.Code, diagnostic.Artifact, diagnostic.Message))];
        }

        var unique = new List<PlannedArtifact>();
        foreach (var group in CratisArtifactPathConflicts.ByPath(planned))
        {
            unique.Add(group.OrderBy(_ => _.RelativePath, StringComparer.Ordinal).First());
            if (group.Count() > 1)
            {
                diagnostics.Add(Error(
                    CratisArtifactPathConflicts.CollisionCode,
                    $"Generated artifact path '{group.Key}' collides with another scaffold or semantic artifact.",
                    request.Model.Application.Id));
            }
        }

        if (unique.Exists(CratisArtifactPathConflicts.IsReserved))
        {
            diagnostics.Add(Error(
                CratisArtifactPathConflicts.ReservedDirectoryCode,
                "The top-level Customizations directory is reserved for user-owned files. Rename the modeled module or feature that would render into it.",
                request.Model.Application.Id));
            return ArtifactRenderPlan.Create(request, [], [.. diagnostics]);
        }

        if (!refusals.IsEmpty)
        {
            if (diagnostics.Exists(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error &&
                !refusals.Any(refusal => refusal.Artifact == diagnostic.Artifact && refusal.Codes.Contains(diagnostic.Code))))
            {
                return ArtifactRenderPlan.Create(request, [], [.. diagnostics]);
            }
            AddSpecificationRefusalSummary(request, diagnostics, refusals);
        }

        // A plan carrying errors never removes files; publication then refuses the leftover classic reducer.
        var required = removals.IsDefault || diagnostics.Exists(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error) ? [] : removals;

        // The layout is applied last: the checks above and the renderers work on application-relative paths.
        var plan = ArtifactRenderPlan.Create(request, [.. RelocateSourceLines(request.Profile, unique)], [.. diagnostics], gaps, refusals, required);
        return ServiceLayout.Plan(request, plan);
    }

    static IEnumerable<PlannedArtifact> RelocateSourceLines(ArtifactRenderProfile profile, IEnumerable<PlannedArtifact> artifacts) =>
        SourceLineMappingInput.TryRead(profile, out var mapping) && mapping is not null
            ? SourceLineDirectives.Relocate(profile, mapping, artifacts)
            : artifacts;

    static SemanticOwnerOmission OmissionFor(OwnerOmissionAttempt? attempt) => attempt?.Omission ?? SemanticOwnerOmission.None;

    static (ImmutableArray<ArtifactRenderDiagnostic> Warnings, ImmutableArray<ArtifactRenderDegradation> Degradations,
        ImmutableArray<ArtifactRenderRefusal> Refusals) OmissionEvidence(OwnerOmissionAttempt? attempt) => attempt?.Evidence ?? ([], [], []);

    static bool PassFailed(List<ArtifactRenderDiagnostic> diagnostics, ImmutableArray<ArtifactRenderRefusal> refusals, OwnerOmissionAttempt? attempt) =>
        diagnostics.Exists(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error) && (refusals.IsEmpty || attempt is not null);

    static (ArtifactRenderPlan Plan, OwnerOmissionAttempt? Attempt) FailedPass(ArtifactRenderRequest request, CratisRenderingOptions options, OwnerOmissionFailure failure, CratisEsmRangeVerdict range, OwnerOmissionAttempt? attempt)
    {
        // No endpoints from this pass will ship. Preserve the original refusals alongside the blockers.
        var refused = CreatePlan(request, [], [.. failure.Diagnostics.Where(diagnostic =>
            diagnostic.Code != ArtifactRenderDegradationCodes.UnsupportedConstruct ||
            (!failure.Context.UnimplementedQueries.ContainsKey(diagnostic.Artifact) &&
                !failure.Context.UnimplementedReadModels.Values.Any(rejection => rejection.Artifact == diagnostic.Artifact))),
            .. failure.Context.UnimplementedQueries.Values.Concat(failure.Context.UnimplementedReadModels.Values).Distinct()]);

        return RenderAround(options, range, attempt, refused, () => RetryOmission(request, options, failure, refused));
    }

    static (ArtifactRenderPlan Plan, OwnerOmissionAttempt? Attempt) RenderAround(
        CratisRenderingOptions options,
        CratisEsmRangeVerdict range,
        OwnerOmissionAttempt? attempt,
        ArtifactRenderPlan refused,
        Func<(ArtifactRenderPlan Plan, OwnerOmissionAttempt? Attempt)> retry)
    {
        // Only an audited ESM pair may render around a failure, and only once; a newer in-range pair keeps the whole-plan refusal.
        if (attempt is not null || options.Strict || range.Standing.Version != EsmVersionStanding.Audited) return (refused, null);
        try
        {
            return retry();
        }
        catch (Exception)
        {
            return (refused, null);
        }
    }

    static (ArtifactRenderPlan Plan, OwnerOmissionAttempt? Attempt) RetryPathConflicts(
        ArtifactRenderRequest request,
        CratisRenderingOptions options,
        OwnerOmissionFailure failure,
        List<PlannedArtifact> artifacts,
        ArtifactRenderPlan refused)
    {
        if (refused.Diagnostics.Any(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && !CratisArtifactPathConflicts.IsConflict(diagnostic))) return (refused, null);
        if (CratisArtifactPathConflicts.Resolve(failure.Context, [.. artifacts, .. SemanticExclusionComments.For(request)]) is not { } owners) return (refused, null);
        if (owners.Slices.IsEmpty) return Retry(request, options, new(SemanticOwnerOmission.None, failure.Context, refused, owners.Specifications));

        OwnerFailed(failure.Context, failure.Diagnostics, [.. owners.Slices]);
        return RetryOmission(request, options, failure, refused, owners.Specifications);
    }

    static (ArtifactRenderPlan Plan, OwnerOmissionAttempt? Attempt) RetryOmission(
        ArtifactRenderRequest request,
        CratisRenderingOptions options,
        OwnerOmissionFailure failure,
        ArtifactRenderPlan refused,
        ImmutableArray<ArtifactRenderDiagnostic> skippedSpecifications = default)
    {
        if (!failure.Diagnostics.Exists(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && failure.Context.OwnerScopedRefusals.Contains(diagnostic))) return (refused, null);
        var index = new SemanticDependencyIndex(failure.Context);
        var roots = SemanticOwnerScopedDegradation.TryRoots(failure.Context, failure.Diagnostics, index, new(false, failure.Removals));
        if (roots is null || SemanticOwnerOmission.Compute(failure.Context, index, roots) is not { } omission) return (refused, null);
        if (!HasCompleteCauses(omission)) return (refused, null);

        // An omitted slice already takes its specifications with it.
        ImmutableArray<ArtifactRenderDiagnostic> skipped = skippedSpecifications.IsDefault ? [] : [.. skippedSpecifications.Where(skip => !omission.Closure.Contains(skip.Artifact))];
        return Retry(request, options, new(omission, failure.Context, refused, skipped));
    }

    static (ArtifactRenderPlan Plan, OwnerOmissionAttempt? Attempt) Retry(ArtifactRenderRequest request, CratisRenderingOptions options, OwnerOmissionAttempt attempt)
    {
        var refused = attempt.Fallback;
        var result = PlanAdmitted(request, options, [], attempt);
        var retryErrors = result.Plan.Diagnostics.Where(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && !refused.Diagnostics.Contains(diagnostic)).ToArray();
        if (retryErrors.Length > 0) return (CreatePlan(request, [], [.. refused.Diagnostics, .. retryErrors]), null);
        return result.Plan.Diagnostics.Any(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error) ? (refused, null) : result;
    }

    static bool HasCompleteCauses(SemanticOwnerOmission omission) =>
        omission.OrderedClosure.All(owner => omission.Causes.TryGetValue(owner, out var roots) && !roots.IsEmpty);

    static (ArtifactRenderPlan Plan, OwnerOmissionAttempt? Attempt) CompletePass(ArtifactRenderPlan plan, CratisEsmRangeVerdict range, OwnerOmissionAttempt? attempt)
    {
        if (attempt is not null)
        {
            if (SemanticOwnerOmission.Overlaps(plan.Artifacts, attempt.Omission.Closure.Union(attempt.SkippedSpecifications.Select(skip => skip.Artifact))).Count > 0)
                throw new InvalidArtifactRenderContract("An artifact realizes an omitted semantic owner.");
            plan = plan.WithAcceptance([.. plan.Degradations, .. attempt.Evidence.Degradations]);
        }
        return (range.Evidence.IsEmpty ? plan : plan.WithPlanEvidence(range.Evidence), attempt);
    }

    static ArtifactRenderPlan FinalizeOmission(ArtifactRenderRequest request, ArtifactRenderPlan plan, CratisRenderingOptions options, OwnerOmissionAttempt? attempt)
    {
        try
        {
            return CratisPlanReports.Finalize(request, CratisPlanAcceptance.Apply(request, plan, options), options, attempt?.Omission.Causes);
        }
        catch (InvalidArtifactRenderContract) when (attempt is not null)
        {
            var warnings = ReleaseBaselineWarnings.For(request);
            var refused = warnings.IsEmpty ? attempt.Fallback : CratisPlanDiagnosticReconstruction.Append(request, attempt.Fallback, warnings);
            return CratisPlanReports.Finalize(request, CratisPlanAcceptance.Apply(request, refused, options), options);
        }
    }

    static void AddSpecificationRefusalSummary(ArtifactRenderRequest request, List<ArtifactRenderDiagnostic> diagnostics, ImmutableArray<ArtifactRenderRefusal> refusals)
    {
        var specifications = refusals.Count(refusal => refusal.Kind == "specification" && refusal.Codes.All(code => !code.StartsWith("STAGE-DEGRADE-", StringComparison.Ordinal)));
        if (specifications == 0) return;
        diagnostics.Add(new("STAGE-PLAN-007", ArtifactRenderDiagnosticSeverity.Information, $"Rendered around {specifications} refused specifications", request.Model.Application.Id));
    }

    static IEnumerable<PlannedArtifact> ContextRuntimeArtifacts(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices, bool hasReducers)
    {
        var reads = SemanticValidationContextRuntime.OperationReads(context, slices);
        if (reads is not (false, false)) yield return Artifact(SemanticRuleContextRuntime.Render(context.RootNamespace, reads));
        if (hasReducers || reads.Tenant)
        {
            yield return Artifact(SemanticReducerContextRuntime.Render(context, hasReducers));
            yield return Artifact(TenantTranslationSource.Render(context.RootNamespace, context.GeneratedTypes));
        }
    }

    // Every slice is attempted so one retry can omit all failing slices together.
    static bool RenderSlices(IReadOnlyList<LocatedSemanticSlice> slices, SemanticApplicationContext context, List<PlannedArtifact> artifacts, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var rendered = true;
        foreach (var located in slices)
        {
            try
            {
                artifacts.AddRange(RenderSlice(located, context));
            }
            catch (Exception exception) when (RenderFailure(exception, located.Slice.Id) is { } failure)
            {
                if (IsOwnerScoped(exception)) OwnerFailed(context, diagnostics, failure);
                else diagnostics.AddRange(failure);
                rendered = false;
            }
        }
        return rendered;
    }

    static List<PlannedArtifact> RenderSlice(LocatedSemanticSlice located, SemanticApplicationContext context)
    {
        var renderer = SemanticSliceArtifactRenderers.Ordered.FirstOrDefault(_ => _.Handles(located)) ??
            throw UnsupportedSemanticRendering.For(nameof(SemanticSliceKind), located.Slice.Kind);

        // Materialized so a failing slice leaves no partial artifacts behind.
        return
        [
            .. renderer.Render(located, context).Select(Artifact),
            .. SemanticEventContractsArtifactRenderer.Render(located, context).Select(Artifact),
            .. LocalizationCatalogs.RenderSlice(located, context)
        ];
    }

    static bool HasOmittableWrapperOwner(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor)
    {
        if (!context.AllowsSliceTypedContextOmission || descriptor.Role == SemanticImplementationRole.PolicyPredicate) return false;
        return descriptor.OperationId is { } owner && owner != context.Application.Id &&
            context.AllSlices.Count(located => located.Declares(owner)) == 1;
    }

    static ArtifactRenderDiagnostic[]? RenderFailure(Exception exception, SemanticId owner) => exception switch
    {
        UnsupportedSemanticRendering unsupported => [Error(unsupported.Code, unsupported.Message, unsupported.Owner ?? owner)],
        InvalidTypedContext => [Error("STAGE-ESM-021", exception.Message, owner)],
        InlineCodeRejected inline => [.. inline.Diagnostics.Select(diagnostic => Error(diagnostic.Code, diagnostic.Message, owner))],
        CSharpImportRejected => [Error(CSharpImportRejected.Code, exception.Message, owner)],
        InvalidGeneratedIdentifier => [Error(InvalidGeneratedIdentifier.DiagnosticCode, exception.Message, owner)],
        _ => null
    };

    static void OwnerFailed(SemanticApplicationContext context, List<ArtifactRenderDiagnostic> diagnostics, ArtifactRenderDiagnostic[] failure)
    {
        diagnostics.AddRange(failure);
        context.OwnerScopedRefusals.AddRange(failure);
    }

    static PlannedArtifact Artifact(RenderedFile file) => PlannedArtifact.CreateText(file.RelativePath, file.Content, file.Sources);

    static ArtifactRenderDiagnostic Error(string code, string message, SemanticId artifact) =>
        new(code, ArtifactRenderDiagnosticSeverity.Error, message, artifact);

    sealed record OwnerOmissionFailure(SemanticApplicationContext Context, List<ArtifactRenderDiagnostic> Diagnostics, ImmutableArray<ArtifactRemoval> Removals);

    sealed record OwnerOmissionAttempt(
        SemanticOwnerOmission Omission,
        SemanticApplicationContext Context,
        ArtifactRenderPlan Fallback,
        ImmutableArray<ArtifactRenderDiagnostic> SkippedSpecifications)
    {
        internal (ImmutableArray<ArtifactRenderDiagnostic> Warnings, ImmutableArray<ArtifactRenderDegradation> Degradations,
            ImmutableArray<ArtifactRenderRefusal> Refusals) Evidence
        { get; } = CreateEvidence(Context, Omission, SkippedSpecifications);

        static (ImmutableArray<ArtifactRenderDiagnostic> Warnings, ImmutableArray<ArtifactRenderDegradation> Degradations,
            ImmutableArray<ArtifactRenderRefusal> Refusals) CreateEvidence(SemanticApplicationContext context, SemanticOwnerOmission omission, ImmutableArray<ArtifactRenderDiagnostic> skipped)
        {
            var omitted = SemanticOwnerScopedDegradation.Evidence(context, omission);
            return (omitted.Warnings.AddRange(skipped), omitted.Degradations, omitted.Refusals.AddRange(skipped.Select(skip => new ArtifactRenderRefusal(skip.Artifact, "specification", [skip.Code]))));
        }
    }
}
