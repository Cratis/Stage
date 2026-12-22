// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Agents;
using Cratis.Stage.Rendering.Cratis.Realization;
using Cratis.Stage.Rendering.Cratis.Scaffolding;
using Cratis.Stage.Rendering.Cratis.Scene;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis;

public static partial class CratisRendering
{
    /// <summary>
    /// Compiles all supplied Screenplay sources and plans only the union of named scopes, never the scaffold.
    /// </summary>
    /// <param name="sources">Files and folders under a stable identity and attachment root.</param>
    /// <param name="selection">The exact authored module, feature, or slice paths.</param>
    /// <param name="options">Application names and optional domain placement.</param>
    /// <param name="cancellationToken">Cancellation of loading and planning.</param>
    /// <returns>The deterministic artifacts, output digest, or typed expected failures.</returns>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    /// <exception cref="InvalidArtifactRenderContract">A render contract is inconsistent.</exception>
    public static async Task<CratisPlanResult> PlanFrom(PlaySources sources, PlanSelection selection, CratisPlanOptions options, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var prepared = Prepare(options, scaffoldOnly: false);
        if (prepared.Diagnostic is not null) return CratisPlanResult.Create(options.ApplicationName, [], [prepared.Diagnostic]);
        var result = await SemanticModelLoader.LoadAsync(sources.Root, sources.Paths, sources.CatalogPath, options.ApplicationName, cancellationToken);
        if (!result.Success)
        {
            return CratisPlanResult.Create(options.ApplicationName, [], [.. result.Diagnostics.Select(diagnostic => new CratisPlanDiagnostic(diagnostic.Code, RenderSeverity(diagnostic.Severity), diagnostic.Message, default, diagnostic.Source))]);
        }
        cancellationToken.ThrowIfCancellationRequested();
        var plan = PlanLoaded(result.Loaded!, selection, options, prepared.Profile!, result.Diagnostics);
        cancellationToken.ThrowIfCancellationRequested();

        return plan;
    }

    /// <summary>
    /// Plans named scopes from an already loaded model without I/O or a scaffold.
    /// </summary>
    /// <param name="loaded">The compiled model, execution plan, and attachments.</param>
    /// <param name="selection">The union of exact authored paths.</param>
    /// <param name="options">Application names and optional domain placement.</param>
    /// <returns>The deterministic output plan or typed expected failures.</returns>
    /// <exception cref="InvalidArtifactRenderContract">A render contract is inconsistent.</exception>
    public static CratisPlanResult PlanFrom(LoadedSemanticModel loaded, PlanSelection selection, CratisPlanOptions options)
    {
        var prepared = Prepare(options, scaffoldOnly: false);

        return prepared.Diagnostic is not null
            ? CratisPlanResult.Create(options.ApplicationName, [], [prepared.Diagnostic], Revision(loaded))
            : PlanLoaded(loaded, selection, options, prepared.Profile!, loaded.LocaleSource is null && loaded.ReceivedDocument is null ? default : loaded.Diagnostics);
    }

    /// <summary>
    /// Plans the application-root scaffold and profile strings without a source model or Scene artifacts.
    /// </summary>
    /// <param name="options">The application, project, and root namespace; Domain must be empty.</param>
    /// <returns>The scaffold artifacts and digest, with no semantic revision or underlying model plan.</returns>
    /// <exception cref="InvalidArtifactRenderContract">A package-owned scaffold input is inconsistent.</exception>
    public static CratisPlanResult PlanScaffold(CratisPlanOptions options)
    {
        var prepared = Prepare(options, scaffoldOnly: true);
        if (prepared.Diagnostic is not null) return CratisPlanResult.Create(options.ApplicationName, [], [prepared.Diagnostic]);
        var profile = prepared.Profile!;
        if (!CratisArtifactRenderProfileAdmission.Matches(new ProfileAdmissionTarget(profile, options.ApplicationName, null, options.ProfileVersion), out var admittedOptions, out var mismatch))
        {
            return CratisPlanResult.Create(options.ApplicationName, [], [ProfileError(mismatch)]);
        }
        if (admittedOptions != new CratisRenderingOptions(options.ProjectName, options.RootNamespace) { Refusals = admittedOptions.Refusals, Strict = admittedOptions.Strict, RepositoryRoot = options.RepositoryRoot, ServiceLayout = options.ServiceLayout, SignedForwardedIdentity = admittedOptions.SignedForwardedIdentity, FileHeader = admittedOptions.FileHeader })
        {
            return CratisPlanResult.Create(options.ApplicationName, [], [ProfileError("The caller's profile project and root namespace must match the plan options.")]);
        }
        var header = ArtifactFileHeader.Apply(profile, [.. CratisScaffoldArtifacts.Render(profile, options.RootNamespace, [])], ArtifactCommentSyntaxes.Default);
        if (header.Refused)
        {
            return CratisPlanResult.Create(options.ApplicationName, [], [.. header.Diagnostics.Select(diagnostic => new CratisPlanDiagnostic(diagnostic.Code, diagnostic.Severity, diagnostic.Message, diagnostic.Artifact, null))]);
        }
        var artifacts = ServiceLayout.Apply(profile, header.Artifacts);
        ImmutableArray<CratisPlanDiagnostic> diagnostics = SceneCompositionInput.IsCarriedBy(profile)
            ? [new("STAGE-PLAN-031", ArtifactRenderDiagnosticSeverity.Information, "Scene artifacts are produced only by application-scope plans.", default, null)]
            : [];

        return CratisPlanResult.Create(options.ApplicationName, [.. artifacts], diagnostics);
    }

    static ArtifactRenderRequest LoadedRequest(LoadedSemanticModel loaded, ArtifactRenderProfile profile, ArtifactRenderScope scope) =>
        new(loaded.Model, loaded.Plan, profile, scope)
        {
            SemanticIdentities = loaded.SemanticIdentities,
            LifecycleExampleOrigins = loaded.LifecycleExampleOrigins,
            IdentityCatalog = loaded.IdentityCatalog,
            ImplementationRequirements = loaded.ImplementationRequirements,
            ImplementationContents = loaded.ImplementationContents,
            AttachmentDiagnostics = loaded.AttachmentDiagnostics,
            TypedContextDescriptors = loaded.TypedContextDescriptors,
            ReleaseBaseline = loaded.ReleaseBaseline
        };

    static CratisPlanResult PlanLoaded(LoadedSemanticModel loaded, PlanSelection selection, CratisPlanOptions options, ArtifactRenderProfile profile, ImmutableArray<SemanticModelLoadDiagnostic> compilationDiagnostics = default)
    {
        ImmutableArray<CratisPlanDiagnostic> sourceDiagnostics = compilationDiagnostics.IsDefault ? [] : [.. compilationDiagnostics.Select(diagnostic => new CratisPlanDiagnostic(diagnostic.Code, RenderSeverity(diagnostic.Severity), diagnostic.Message, default, diagnostic.Source))];
        if (loaded.Model.Application.Name != options.ApplicationName)
        {
            return CratisPlanResult.Create(options.ApplicationName, [], [.. sourceDiagnostics, CratisPlanResult.Error("STAGE-PLAN-030", "The options' application name must match the loaded application.")], Revision(loaded));
        }
        var resolved = PlanSelectionResolver.Resolve(loaded.Model.Application, selection);
        if (!resolved.Diagnostics.IsEmpty) return CratisPlanResult.Create(options.ApplicationName, [], [.. sourceDiagnostics, .. resolved.Diagnostics], Revision(loaded));
        if (options.UserInterface is { } userInterface)
        {
            if (profile.Inputs.Any(input => input.Name == UserInterfaceInput.Name))
            {
                return CratisPlanResult.Create(options.ApplicationName, [], [.. sourceDiagnostics, ProfileError("The caller's profile must omit the user interface input when the UserInterface option is set.")], Revision(loaded));
            }

            var present = userInterface.Entries.IsDefaultOrEmpty ? ([], []) : PlanSelectionResolver.Resolve(loaded.Model.Application, userInterface);
            if (!present.Diagnostics.IsEmpty)
            {
                return CratisPlanResult.Create(options.ApplicationName, [], [.. sourceDiagnostics, .. present.Diagnostics.Select(diagnostic => diagnostic with { Message = $"User interface selection: {diagnostic.Message}" })], Revision(loaded));
            }

            profile = UserInterfaceInput.With(profile, PlanSelectionResolver.Slices(loaded.Model.Application, present.Scopes));
        }
        if (!options.UserInterfaceDomains.IsDefaultOrEmpty)
        {
            var (domains, diagnostic) = UserInterfaceDomains(loaded, options, profile);
            if (diagnostic is not null)
            {
                return CratisPlanResult.Create(options.ApplicationName, [], [.. sourceDiagnostics, diagnostic], Revision(loaded));
            }

            profile = UserInterfaceDomainsInput.With(profile, domains!);
        }
        (profile, var localeDiagnostics) = AdmitSourceLocale(profile, loaded.LocaleSource);
        if (!localeDiagnostics.IsEmpty)
        {
            return CratisPlanResult.Create(options.ApplicationName, [], sourceDiagnostics.AddRange(localeDiagnostics), Revision(loaded));
        }

        profile = Realization.ApplicationRealizationInput.With(profile, loaded.Realization);
        profile = Realization.ModelAssetsInput.With(profile, loaded.ModelAssets);
        profile = PassiveReadModelsInput.With(profile, loaded.PassiveReadModels);
        profile = Realization.SinksInput.With(profile, loaded.Realization.Sinks);
        profile = Realization.RehearsalsInput.With(profile, loaded.Realization.Rehearsals);
        var request = LoadedRequest(loaded, profile, resolved.Scopes[0]) with { AdditionalScopes = resolved.Scopes.RemoveAt(0), ReceivedDocument = loaded.ReceivedDocument };
        if (!CratisArtifactRenderProfileAdmission.Matches(request, options.ProfileVersion, out var admittedOptions, out var mismatch))
        {
            return CratisPlanResult.Create(options.ApplicationName, [], [.. sourceDiagnostics, ProfileError(mismatch)], Revision(loaded));
        }
        if (admittedOptions != new CratisRenderingOptions(options.ProjectName, options.RootNamespace) { Refusals = admittedOptions.Refusals, Strict = admittedOptions.Strict, RepositoryRoot = options.RepositoryRoot, ServiceLayout = options.ServiceLayout, SignedForwardedIdentity = admittedOptions.SignedForwardedIdentity, FileHeader = admittedOptions.FileHeader })
        {
            return CratisPlanResult.Create(options.ApplicationName, [], [.. sourceDiagnostics, ProfileError("The caller's profile project and root namespace must match the plan options.")], Revision(loaded));
        }
        var context = new SemanticApplicationContext(request, admittedOptions);
        if (context.SelectedSlices().Count == 0)
        {
            return CratisPlanResult.Create(options.ApplicationName, [], [.. sourceDiagnostics, CratisPlanResult.Error("STAGE-PLAN-014", "The selection matches no slices.")], Revision(loaded));
        }
        var plan = new CratisArtifactRenderPlanner().Plan(request);

        var diagnostics = sourceDiagnostics.AddRange(plan.Diagnostics.Select(diagnostic => new CratisPlanDiagnostic(
            diagnostic.Code,
            diagnostic.Severity,
            diagnostic.Message,
            diagnostic.Artifact,
            diagnostic.Source is { } location ? string.Create(CultureInfo.InvariantCulture, $"{location.Path}:{location.Line}:{location.Column}") : null)));
        if (!sourceDiagnostics.IsEmpty)
        {
            plan = CratisPlanDiagnosticReconstruction.Append(
                request,
                plan,
                [.. sourceDiagnostics.Select(diagnostic => new ArtifactRenderDiagnostic(diagnostic.Code, diagnostic.Severity, diagnostic.Source is null ? diagnostic.Message : $"{diagnostic.Source}: {diagnostic.Message}", diagnostic.Artifact))]);
        }

        diagnostics = AgentsSuggestion.AppendIfRequested(diagnostics, options.SuggestAgents, plan, loaded.Model.Application);
        return CratisPlanResult.Create(plan.ApplicationName, plan.Artifacts, diagnostics, plan.SemanticRevision, plan);
    }

    static SemanticRevision Revision(LoadedSemanticModel loaded) => loaded.ReceivedDocument?.Revision ?? loaded.Model.Revision;

    static (ArtifactRenderProfile Profile, ImmutableArray<CratisPlanDiagnostic> Diagnostics) AdmitSourceLocale(ArtifactRenderProfile profile, ModelLocaleSource? source)
    {
        if (source is null) return (profile, []);

        try
        {
            var catalogs = profile.Inputs.Where(input => input.Name == StringsCatalogInput.Name).ToArray();
            if (catalogs.Length > 0)
            {
                // Invalid or duplicate inputs are reported by normal profile admission.
                if (catalogs.Length == 1 && StringsCatalogInput.TryRead(catalogs[0], out var catalog))
                {
                    StringsCatalogInput.Resolve(source.Application, catalog!.Locales.Keys, catalog.DefaultLocale);
                }

                return (profile, []);
            }

            if (source.ReadFailure is { } failure)
            {
                return (profile, [new(failure.Code, RenderSeverity(failure.Severity), failure.Message, default, failure.Source)]);
            }

            var input = StringsCatalogInput.Create(source.Files, null, source.Application);
            return (ArtifactRenderProfile.Create(profile.Target, profile.TargetVersion, profile.Renderer, profile.RendererVersion, [.. profile.Inputs, input]), []);
        }
        catch (ModelDefaultLocaleRefused exception)
        {
            return (profile, [.. exception.Diagnostics.Select(diagnostic => new CratisPlanDiagnostic(
                diagnostic.Code, RenderSeverity(diagnostic.Severity), diagnostic.Message, default, ModelDefaultLocaleRefused.DiagnosticSource(diagnostic)))]);
        }
        catch (InvalidCratisBackendApplicationScaffold exception)
        {
            return (profile, [ProfileError(exception.Message)]);
        }
    }

    static ArtifactRenderDiagnosticSeverity RenderSeverity(DiagnosticSeverity severity) => severity switch
    {
        DiagnosticSeverity.Error => ArtifactRenderDiagnosticSeverity.Error,
        DiagnosticSeverity.Warning => ArtifactRenderDiagnosticSeverity.Warning,
        _ => ArtifactRenderDiagnosticSeverity.Information
    };

    static CratisPlanDiagnostic ProfileError(string mismatch) =>
        CratisPlanResult.Error("STAGE-CRATIS-001", $"The artifact render profile is not the exact package-owned Cratis profile. {mismatch}");

    static CratisPlanDiagnostic? OptionsError(CratisPlanOptions options, bool scaffoldOnly)
    {
        if (scaffoldOnly && options.Domain.Length > 0) return CratisPlanResult.Error("STAGE-PLAN-022", "Scaffold-only planning does not accept a domain.");

        return options.ServiceLayout && options.RepositoryRoot
            ? CratisPlanResult.Error("STAGE-PLAN-028", "ServiceLayout and RepositoryRoot cannot be combined; the repository plan owns repository-root files.")
            : null;
    }

    static (ArtifactRenderProfile? Profile, CratisPlanDiagnostic? Diagnostic) Prepare(CratisPlanOptions options, bool scaffoldOnly)
    {
        if (OptionsError(options, scaffoldOnly) is { } optionsError) return (null, optionsError);
        if (!DomainPlacementInput.TryNormalize(options.Domain, out var domain))
        {
            return (null, CratisPlanResult.Error("STAGE-PLAN-020", "Domain must contain valid relative C# name segments, without traversal or empty segments."));
        }
        if (CratisBackendApplicationScaffoldProfile.ForVersion(options.ProfileVersion) is not { } scaffoldProfile)
        {
            return (null, CratisPlanResult.Error("STAGE-PLAN-032", $"The scaffold profile version '{options.ProfileVersion}' is not supported."));
        }
        try
        {
            var profile = CreateProfile(
                options.ApplicationName,
                new(options.ProjectName, options.RootNamespace) { RepositoryRoot = options.RepositoryRoot, ServiceLayout = options.ServiceLayout },
                null,
                null,
                null,
                null,
                ListsPrimeReact(null),
                scaffoldProfile);
            if (DomainPlacementInput.IsReserved(domain, profile))
            {
                return (null, CratisPlanResult.Error("STAGE-PLAN-021", "Domain collides with an application-root scaffold or reserved folder."));
            }

            if (options.Profile is { } supplied)
            {
                if (supplied.Inputs.Any(input => input.Name == DomainPlacementInput.Name))
                {
                    return (null, ProfileError("The caller's profile must omit domain placement; use the Domain option."));
                }
                profile = supplied;
            }

            if (!options.OriginContracts.IsDefaultOrEmpty && profile.Inputs.Any(input => input.Name == OriginContractsInput.Name))
            {
                return (null, ProfileError("The caller's profile must omit origin contracts when the OriginContracts option is set."));
            }
            if (!OriginContractsInput.TryWith(profile, options.OriginContracts, out profile))
            {
                return (null, CratisPlanResult.Error(OriginContractsInput.InvalidImportCode, "Origin contracts require valid, supported manifests with unique event stores and relative project paths matching the manifest project names."));
            }
            if (scaffoldOnly && !options.OriginContracts.IsDefaultOrEmpty)
            {
                return (null, CratisPlanResult.Error(OriginContractsInput.InvalidImportCode, "Origin contracts imports require a source model and cannot be used for scaffold-only planning."));
            }

            return PrepareStrictProfile(options, profile, domain);
        }
        catch (InvalidCratisBackendApplicationScaffold exception)
        {
            return (null, CratisPlanResult.Error("STAGE-PLAN-030", exception.Message));
        }
    }
}
