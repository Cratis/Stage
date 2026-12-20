// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Scene.Engine.Packages;
using Cratis.Scene.Model.Packages;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Syntax;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Realization;
using Cratis.Stage.Rendering.Cratis.Scaffolding;
using Cratis.Stage.Rendering.Cratis.Scene;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Rendering.Cratis.Shipped;

namespace Cratis.Stage.Rendering.Cratis;

/// <summary>
/// Represents the explicit destination-independent names selected for a Cratis artifact plan.
/// </summary>
/// <param name="ProjectName">The generated project and solution file name.</param>
/// <param name="RootNamespace">The generated C# root namespace.</param>
public sealed record CratisRenderingOptions(string ProjectName, string RootNamespace)
{
    /// <summary>
    /// Gets the requested gap policy. Refuse is the default. This option has no effect until the target supports gap rendering.
    /// </summary>
    public ImplementationGapMode ImplementationGaps { get; init; } = ImplementationGapMode.Refuse;

    /// <summary>
    /// Gets the refusal mode admitted from the hashed profile input.
    /// </summary>
    public ArtifactRefusalMode Refusals { get; init; } = ArtifactRefusalMode.Refuse;

    /// <summary>Gets whether validated degradation fails acceptance without discarding safe generated artifacts.</summary>
    public bool Strict { get; init; }

    /// <summary>
    /// Gets a value indicating whether the application root is the repository root, which adds the repository's
    /// continuous integration files to the scaffold. It is inferred from the hashed profile's .github folder inputs.
    /// </summary>
    public bool RepositoryRoot { get; init; }

    /// <summary>
    /// Gets a value indicating whether the application is one service of a multi-service repository, which places every
    /// artifact under <c language="csharp">Source/{ProjectName}/</c>. It is carried by the hashed profile. See
    /// <see cref="CratisPlanOptions.ServiceLayout"/>.
    /// </summary>
    public bool ServiceLayout { get; init; }

    /// <summary>
    /// Gets a value indicating whether an application with authentication verifies the identity AuthProxy forwards by its
    /// signature. It is carried by the hashed profile. See <see cref="CratisPlanOptions.SignedForwardedIdentity"/>.
    /// </summary>
    public bool SignedForwardedIdentity { get; init; }

    /// <summary>
    /// Gets the plain-text lines every generated code file starts with, carried by the hashed profile. Empty, the
    /// default, writes no header at all. See <see cref="CratisPlanOptions.FileHeader"/>.
    /// </summary>
    public ImmutableArray<string> FileHeader { get; init; } = [];
}

/// <summary>
/// Provides the complete package-owned Cratis v1 target policy used by every planning caller.
/// </summary>
public static partial class CratisRendering
{
    /// <summary>
    /// The only Stage v1 forward-rendering target identity.
    /// </summary>
    public const string TargetId = "cratis";

    /// <summary>
    /// The stable renderer identity admitted by the planner.
    /// </summary>
    public const string RendererId = "Cratis.Stage.Rendering.Cratis";

    /// <summary>
    /// The exact renderer implementation version.
    /// </summary>
    public const string RendererVersion = "1";

    /// <summary>
    /// Gets the exact Cratis integration target version.
    /// </summary>
    public static string TargetVersion => Dependencies.CratisPackageVersion;

    /// <summary>
    /// Gets the packages this target renders without any approval: the Scene core vocabulary, the Scene web
    /// components, the Cratis component library, the PrimeReact widgets and the default blueprint the Stage frontend ships.
    /// </summary>
    /// <remarks>
    /// This is the catalog a <c language="csharp">ui profile</c> is resolved against. A package outside it is only
    /// renderable when the application approves it with an <see cref="ApprovedPackageSet"/>; use
    /// <see cref="CatalogWith"/> to resolve against both.
    /// </remarks>
    public static IReadOnlyList<ScenePackage> ShippedPackages { get; } =
    [
        .. ShippedPackageManifests.All.Where(package => package.Name == StageShippedPackages.Core),
        new(StageShippedPackages.SceneWeb, "1.0.0", PackageKind.ComponentLibrary, [], [], [], [], [], []),
        new(
            StageShippedPackages.CratisComponents,
            Dependencies.FrontendPackageSet.ComponentsPackageVersion,
            PackageKind.ComponentLibrary,
            [],
            [.. ShippedPackageManifests.All.Single(package => package.Name == StageShippedPackages.CratisComponents).Components],
            [],
            [],
            [],
            []),
        .. ShippedPackageManifests.All.Where(package => package.Name == StageShippedPackages.PrimeReact || package.Name == StageShippedPackages.DefaultBlueprint)
    ];

    /// <summary>
    /// Gets the names of <see cref="ShippedPackages"/>, which an approved package may not reuse.
    /// </summary>
    public static IReadOnlyList<string> ShippedPackageNames { get; } = [.. ShippedPackages.Select(package => package.Name)];

    /// <summary>
    /// Gets the exact dependency and runtime pins carried by the current profile.
    /// </summary>
    public static CratisBackendApplicationScaffoldProfile Dependencies => CratisBackendApplicationScaffoldProfile.Version3;

    /// <summary>
    /// Gets the catalog a <c language="csharp">ui profile</c> resolves against: the shipped packages and the approved ones.
    /// </summary>
    /// <param name="approvedPackages">The application's approved packages, or null for none.</param>
    /// <returns>The shipped packages followed by the approved packages' manifests.</returns>
    public static IReadOnlyList<ScenePackage> CatalogWith(ApprovedPackageSet? approvedPackages) =>
        [.. ShippedPackages, .. approvedPackages?.Catalog ?? []];

    /// <summary>
    /// Creates the complete immutable target profile, including all exact backend and frontend scaffold bytes and hashes.
    /// </summary>
    /// <param name="applicationName">The semantic application name used for persistent stores.</param>
    /// <param name="options">The explicit project and root namespace choices.</param>
    /// <returns>The exact package-owned Cratis profile.</returns>
    /// <exception cref="InvalidCratisBackendApplicationScaffold">Thrown when the application name or explicit options are invalid.</exception>
    public static ArtifactRenderProfile CreateProfile(string applicationName, CratisRenderingOptions options) =>
        CreateProfile(applicationName, options, null);

    /// <summary>
    /// Creates the complete immutable target profile, carrying a composed Scene alongside the scaffold bytes.
    /// </summary>
    /// <param name="applicationName">The semantic application name used for persistent stores.</param>
    /// <param name="options">The explicit project and root namespace choices.</param>
    /// <param name="scene">The composed Scene application, or <c language="csharp">null</c> for an application that declares no screens.</param>
    /// <returns>The exact package-owned Cratis profile.</returns>
    /// <remarks>
    /// Scene is supplied rather than derived. The caller compiles Screenplay once and already holds both views of
    /// that compile - the executable semantic model and the translated Scene - so re-deriving a screen here would
    /// mean a second translation of the same source. The semantic model carries no screen, layout, view or binding
    /// at all, so it could not be the source of one anyway.
    /// <para>
    /// An application that declares no screens plans exactly what it planned before: no Scene payload, no binding
    /// module, and byte-identical scaffold output.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidCratisBackendApplicationScaffold">Thrown when the application name or explicit options are invalid.</exception>
    public static ArtifactRenderProfile CreateProfile(
        string applicationName,
        CratisRenderingOptions options,
        SceneApplication? scene) => CreateProfile(applicationName, options, scene, null, null);

    /// <summary>
    /// Creates the profile with validated locale resources from companion Screenplay strings files.
    /// </summary>
    /// <param name="applicationName">The semantic application name.</param>
    /// <param name="options">The explicit project and namespace choices.</param>
    /// <param name="scene">The optional composed Scene.</param>
    /// <param name="stringsFiles">Relative file names and original contents of companion .strings files, or null for no catalog.</param>
    /// <param name="defaultLocale">The locale required to contain every referenced message key.</param>
    /// <returns>The immutable Cratis render profile.</returns>
    /// <exception cref="InvalidCratisBackendApplicationScaffold">Thrown when the options or strings input is invalid.</exception>
    /// <exception cref="UnsupportedGuardedScreenAction">Thrown when the Scene contains guarded screen actions.</exception>
    /// <exception cref="UnsupportedGuardedInteraction">Thrown when the Scene contains guarded interaction alternatives.</exception>
    public static ArtifactRenderProfile CreateProfile(
        string applicationName,
        CratisRenderingOptions options,
        SceneApplication? scene,
        IReadOnlyDictionary<string, string>? stringsFiles,
        string? defaultLocale) => CreateProfile(applicationName, options, scene, stringsFiles, defaultLocale, null);

    /// <summary>
    /// Creates the profile for an application whose frontend is also composed with custom runtime packages.
    /// </summary>
    /// <param name="applicationName">The semantic application name.</param>
    /// <param name="options">The explicit project and namespace choices.</param>
    /// <param name="scene">The optional composed Scene.</param>
    /// <param name="stringsFiles">Relative file names and original contents of companion .strings files, or null for no catalog.</param>
    /// <param name="defaultLocale">The locale required to contain every referenced message key.</param>
    /// <param name="approvedPackages">The custom runtime packages the application approved, or null for none.</param>
    /// <returns>The immutable Cratis render profile.</returns>
    /// <remarks>
    /// The set travels as the scaffold input <c language="shell">approved-packages.json</c>, and the frontend that installs and loads
    /// those packages is generated from it, so admission can regenerate both from the document and refuse a profile that
    /// differs. An application with no approved packages plans exactly what it planned before.
    /// </remarks>
    /// <exception cref="InvalidCratisBackendApplicationScaffold">Thrown when the options, strings input or approved packages are invalid.</exception>
    /// <exception cref="InvalidArtifactRenderContract">The Scene contains conversion errors.</exception>
    public static ArtifactRenderProfile CreateProfile(
        string applicationName,
        CratisRenderingOptions options,
        SceneApplication? scene,
        IReadOnlyDictionary<string, string>? stringsFiles,
        string? defaultLocale,
        ApprovedPackageSet? approvedPackages) =>
        CreateProfile(applicationName, options, scene, stringsFiles, defaultLocale, approvedPackages, ListsPrimeReact(scene?.UiProfiles.SelectMany(profile => profile.Packages)));

    /// <summary>
    /// Adds declaring-slice screen partitions from the compilation that owns the profile's translated Scene.
    /// </summary>
    /// <param name="profile">The resolved profile carrying the translated Scene when screens are authored.</param>
    /// <param name="compilation">The compilation whose syntax and slice identities own the screens.</param>
    /// <returns>The profile with versioned, hashed screen partitions.</returns>
    /// <exception cref="InvalidArtifactRenderContract">The Scene and compilation disagree or ownership cannot be resolved uniquely.</exception>
    public static ArtifactRenderProfile WithScreenPartitions(ArtifactRenderProfile profile, SemanticCompilation compilation)
    {
        var input = ScreenPartitionsInput.Create(profile, compilation);

        return ArtifactRenderProfile.Create(profile.Target, profile.TargetVersion, profile.Renderer, profile.RendererVersion, [.. profile.Inputs.Where(existing => existing.Name != ScreenPartitionsInput.Name), input]);
    }

    /// <summary>
    /// Adds syntax-only documentation from the same compilation as a versioned, hashed renderer input.
    /// </summary>
    /// <param name="profile">The resolved profile, including any Scene or strings inputs.</param>
    /// <param name="compilation">The compilation whose syntax and semantic identities own the metadata.</param>
    /// <returns>The profile with documentation included, or the original profile when none is authored.</returns>
    /// <exception cref="InvalidArtifactRenderContract">Thrown when the compilation metadata is inconsistent or contains invalid XML characters.</exception>
    public static ArtifactRenderProfile WithAuthoringMetadata(ArtifactRenderProfile profile, SemanticCompilation compilation)
    {
        var input = AuthoringMetadataInput.Create(compilation);
        var inputs = profile.Inputs.Where(existing => existing.Name != AuthoringMetadataInput.Name).ToImmutableArray();
        return input is null && inputs.Length == profile.Inputs.Length ? profile : ArtifactRenderProfile.Create(
            profile.Target,
            profile.TargetVersion,
            profile.Renderer,
            profile.RendererVersion,
            input is null ? inputs : inputs.Add(input));
    }

    /// <summary>
    /// Adds what the executable model does not carry - the identity providers, personas and onboarding of the application, with the files
    /// onboarding refers to - so the rendered application trusts the identity AuthProxy forwards and provisions from Ante's outcomes.
    /// </summary>
    /// <param name="profile">The resolved profile.</param>
    /// <param name="compilation">The compilation whose documents declare the authentication and onboarding.</param>
    /// <param name="physicalModelRoot">The folder holding the <c language="text">.play</c> files on disk, which the images of the onboarding emails are read from; omitted, there are none.</param>
    /// <returns>The profile carrying realization, explicit passive identities, named sinks and rehearsals, or unchanged when none are declared.</returns>
    public static ArtifactRenderProfile WithRealization(ArtifactRenderProfile profile, SemanticCompilation compilation, string? physicalModelRoot = null)
    {
        var realization = ApplicationRealization.From(compilation, physicalModelRoot);
        return ExcludedReadModelsInput.With(
            WithRehearsals(WithSinks(WithPassiveReadModels(WithRealization(profile, realization), compilation), compilation), realization.Rehearsals),
            compilation);
    }

    /// <summary>
    /// Attaches binary assets independently of identity providers, personas and onboarding.
    /// </summary>
    /// <param name="profile">The resolved profile.</param>
    /// <param name="physicalModelRoot">The model directory, or a single model file whose directory contains assets.</param>
    /// <returns>The profile carrying canonical assets, replacing any existing attachment.</returns>
    public static ArtifactRenderProfile WithModelAssets(ArtifactRenderProfile profile, string physicalModelRoot) => ModelAssetsInput.With(profile, ModelAssets.Read(physicalModelRoot));

    /// <summary>
    /// Adds the named sinks of the same compilation, and the read models and graphs that choose one, to the hashed render profile.
    /// Portable ESM bytes do not carry sinks; profiles without this input store everything in the default sinks.
    /// </summary>
    /// <param name="profile">The resolved profile.</param>
    /// <param name="compilation">The compilation carrying the sink declarations and directives.</param>
    /// <returns>The profile with canonical sink metadata, or unchanged when none was authored.</returns>
    public static ArtifactRenderProfile WithSinks(ArtifactRenderProfile profile, SemanticCompilation compilation) =>
        SinksInput.With(profile, RealizedSinks.From(compilation));

    /// <summary>
    /// Adds the rehearsals of the application, and the system settings that have their own value in one of them, to the hashed render profile.
    /// The generated application declares each rehearsal with its preset through Arc and binds the rehearsal values under
    /// <c language="text">rehearsals:&lt;Name&gt;</c>; profiles without this input declare no rehearsal.
    /// </summary>
    /// <param name="profile">The resolved profile.</param>
    /// <param name="rehearsals">The <see cref="RealizedRehearsals"/>, for example from <see cref="RealizedRehearsals.From"/>.</param>
    /// <returns>The profile with canonical rehearsal metadata, or unchanged when none was declared.</returns>
    public static ArtifactRenderProfile WithRehearsals(ArtifactRenderProfile profile, RealizedRehearsals rehearsals) =>
        RehearsalsInput.With(profile, rehearsals);

    /// <summary>
    /// Adds explicitly passive read-model identities from the same compilation to the hashed render profile.
    /// Portable ESM bytes do not carry passivity; profiles without this input retain active behavior.
    /// </summary>
    /// <param name="profile">The resolved profile.</param>
    /// <param name="compilation">The compilation carrying the explicit passive declarations.</param>
    /// <returns>The profile with canonical passive metadata, or unchanged when none was authored.</returns>
    public static ArtifactRenderProfile WithPassiveReadModels(ArtifactRenderProfile profile, SemanticCompilation compilation) =>
        PassiveReadModelsInput.With(profile, compilation.PassiveReadModels);

    /// <summary>
    /// Adds the realization of the application to the profile.
    /// </summary>
    /// <param name="profile">The resolved profile.</param>
    /// <param name="realization">The <see cref="ApplicationRealization"/>, for example from <c language="csharp">ApplicationRealization.From</c>.</param>
    /// <returns>The profile carrying the realization input, replacing any existing one.</returns>
    public static ArtifactRenderProfile WithRealization(ArtifactRenderProfile profile, ApplicationRealization realization) =>
        ApplicationRealizationInput.With(profile, realization);

    /// <summary>
    /// Maps spliced inline authored bodies back to their <c language="text">.play</c> lines with <c language="csharp">#line</c> directives.
    /// </summary>
    /// <param name="profile">The resolved profile.</param>
    /// <param name="modelRoot">The path from the destination root to the folder holding the <c language="text">.play</c> files, with <c language="text">/</c> separators; empty when they share the destination root.</param>
    /// <param name="compilation">The compilation whose documents the bodies were authored in.</param>
    /// <returns>The profile carrying the source line mapping input, replacing any existing one.</returns>
    /// <exception cref="InvalidArtifactRenderContract">Thrown when a path is not a relative path made of plain segments.</exception>
    public static ArtifactRenderProfile WithSourceLineMapping(ArtifactRenderProfile profile, string modelRoot, SemanticCompilation compilation)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        return WithSourceLineMapping(profile, modelRoot, compilation.Documents.Documents.Select(document => KeyValuePair.Create(document.Id, document.DisplayPath)));
    }

    /// <summary>
    /// Maps spliced inline authored bodies back to their <c language="text">.play</c> lines with <c language="csharp">#line</c> directives.
    /// </summary>
    /// <param name="profile">The resolved profile.</param>
    /// <param name="modelRoot">The path from the destination root to the folder holding the <c language="text">.play</c> files, with <c language="text">/</c> separators; empty when they share the destination root.</param>
    /// <param name="documents">The document identities with their display paths relative to the model root.</param>
    /// <returns>The profile carrying the source line mapping input, replacing any existing one.</returns>
    /// <exception cref="InvalidArtifactRenderContract">Thrown when a path is not a relative path made of plain segments.</exception>
    public static ArtifactRenderProfile WithSourceLineMapping(ArtifactRenderProfile profile, string modelRoot, IEnumerable<KeyValuePair<DocumentId, string>> documents) =>
        ArtifactRenderProfile.Create(
            profile.Target,
            profile.TargetVersion,
            profile.Renderer,
            profile.RendererVersion,
            [.. profile.Inputs.Where(existing => existing.Name != SourceLineMappingInput.Name), SourceLineMappingInput.Create(modelRoot, documents)]);

    /// <summary>
    /// Plans exact Cratis artifacts without file-system, process, network, environment, random, or clock access.
    /// </summary>
    /// <param name="model">The immutable executable semantic model.</param>
    /// <param name="executionPlan">The capability-admitted execution plan for <paramref name="model"/>.</param>
    /// <param name="scope">The explicit application, module, feature, or slice scope.</param>
    /// <param name="options">The explicit project and root namespace choices.</param>
    /// <returns>The complete deterministic artifact plan.</returns>
    /// <remarks>
    /// A caller that authored screens passes its own composition to <see cref="CreateProfile(string, CratisRenderingOptions, SceneApplication?)"/>.
    /// A caller that did not gets a default screen composed from the model itself, so a generated application
    /// is usable without hand-writing one first.
    /// </remarks>
    public static ArtifactRenderPlan Plan(
        ExecutableSemanticModel model,
        SemanticExecutionPlan executionPlan,
        ArtifactRenderScope scope,
        CratisRenderingOptions options)
    {
        var profile = CreateProfile(model.Application.Name, options);
        var request = new ArtifactRenderRequest(model, executionPlan, profile, scope);

        return new CratisArtifactRenderPlanner().Plan(request);
    }

    /// <summary>Plans artifacts from a Screenplay load, preserving authored lifecycle expectation positions.</summary>
    /// <param name="loaded">The executable model and source information from the same compilation.</param>
    /// <param name="scope">The requested semantic scope.</param>
    /// <param name="options">The project and namespace options.</param>
    /// <returns>The deterministic render plan with available authored positions.</returns>
    public static ArtifactRenderPlan Plan(LoadedSemanticModel loaded, ArtifactRenderScope scope, CratisRenderingOptions options)
    {
        var profile = CreateProfile(loaded.Model.Application.Name, options);
        return new CratisArtifactRenderPlanner().Plan(LoadedRequest(loaded, profile, scope));
    }

    /// <summary>Plans artifacts with compiler requirements and resolved implementation bodies.</summary>
    /// <param name="model">The executable semantic model.</param>
    /// <param name="executionPlan">The admitted execution plan.</param>
    /// <param name="scope">The requested semantic scope.</param>
    /// <param name="options">The project and namespace options.</param>
    /// <param name="requirements">The requirements emitted for this compilation.</param>
    /// <param name="contents">Resolved bodies keyed by requirement identity.</param>
    /// <returns>The deterministic render plan, or diagnostics if an attachment is stale or missing.</returns>
    public static ArtifactRenderPlan Plan(
        ExecutableSemanticModel model,
        SemanticExecutionPlan executionPlan,
        ArtifactRenderScope scope,
        CratisRenderingOptions options,
        ImmutableArray<SemanticImplementationRequirement> requirements,
        ImmutableDictionary<string, string> contents)
        => Plan(model, executionPlan, scope, options, requirements, contents, []);

    /// <summary>Plans with the loader's attachment diagnostics preserved for refused files.</summary>
    /// <param name="model">The executable semantic model.</param>
    /// <param name="executionPlan">The admitted execution plan.</param>
    /// <param name="scope">The requested semantic scope.</param>
    /// <param name="options">The project and namespace options.</param>
    /// <param name="requirements">The compilation's requirements.</param>
    /// <param name="contents">Resolved bodies keyed by requirement identity.</param>
    /// <param name="attachmentDiagnostics">The attachment loader's diagnostics.</param>
    /// <returns>The render plan or blocking diagnostics.</returns>
    public static ArtifactRenderPlan Plan(
        ExecutableSemanticModel model,
        SemanticExecutionPlan executionPlan,
        ArtifactRenderScope scope,
        CratisRenderingOptions options,
        ImmutableArray<SemanticImplementationRequirement> requirements,
        ImmutableDictionary<string, string> contents,
        ImmutableArray<Diagnostic> attachmentDiagnostics)
        => Plan(model, executionPlan, scope, options, requirements, contents, attachmentDiagnostics, []);

    /// <summary>Plans with attachment diagnostics and typed contexts from one compilation.</summary>
    /// <param name="model">The executable semantic model.</param>
    /// <param name="executionPlan">The admitted execution plan.</param>
    /// <param name="scope">The requested semantic scope.</param>
    /// <param name="options">The project and namespace options.</param>
    /// <param name="requirements">The compilation's requirements.</param>
    /// <param name="contents">Resolved bodies keyed by requirement identity.</param>
    /// <param name="attachmentDiagnostics">The attachment loader's diagnostics.</param>
    /// <param name="descriptors">Typed contexts from the same compilation.</param>
    /// <returns>The render plan or blocking diagnostics.</returns>
    public static ArtifactRenderPlan Plan(
        ExecutableSemanticModel model,
        SemanticExecutionPlan executionPlan,
        ArtifactRenderScope scope,
        CratisRenderingOptions options,
        ImmutableArray<SemanticImplementationRequirement> requirements,
        ImmutableDictionary<string, string> contents,
        ImmutableArray<Diagnostic> attachmentDiagnostics,
        ImmutableArray<SemanticTypedContextDescriptor> descriptors)
    {
        var profile = CreateProfile(model.Application.Name, options);
        var request = new ArtifactRenderRequest(model, executionPlan, profile, scope)
        {
            ImplementationRequirements = requirements,
            TypedContextDescriptors = descriptors,
            ImplementationContents = contents,
            AttachmentDiagnostics = attachmentDiagnostics
        };
        return new CratisArtifactRenderPlanner().Plan(request);
    }

    /// <summary>
    /// Gets whether the packages a ui profile lists include <c language="text">PrimeReact</c>, the component library an application opts in to.
    /// </summary>
    /// <param name="listedPackages">The packages the ui profile lists, or null for none.</param>
    /// <returns>Whether PrimeReact is listed.</returns>
    public static bool ListsPrimeReact(IEnumerable<string>? listedPackages) =>
        listedPackages?.Contains(StageShippedPackages.PrimeReact, StringComparer.Ordinal) == true;

    /// <summary>
    /// Creates the complete immutable target profile for an application that does or does not list <c language="text">PrimeReact</c> in its ui profile.
    /// </summary>
    /// <param name="applicationName">The semantic application name used for persistent stores.</param>
    /// <param name="options">The explicit project and root namespace choices.</param>
    /// <param name="scene">The optional composed Scene.</param>
    /// <param name="stringsFiles">Relative file names and original contents of companion .strings files, or null for no catalog.</param>
    /// <param name="defaultLocale">The locale required to contain every referenced message key.</param>
    /// <param name="approvedPackages">The custom runtime packages the application approved, or null for none.</param>
    /// <param name="usesPrimeReact">Whether the ui profile lists <c language="text">PrimeReact</c>.</param>
    /// <returns>The immutable Cratis render profile.</returns>
    /// <remarks>
    /// A host that composes the Scene input itself, and so passes a null <paramref name="scene"/>, passes the authored ui profile's
    /// choice here (see <see cref="ListsPrimeReact(IEnumerable{string}?)"/>) and appends the matching <c language="shell">scene.json</c> input.
    /// Admission reads the choice from that Scene input's ui profiles, so the two must agree.
    /// </remarks>
    /// <exception cref="InvalidCratisBackendApplicationScaffold">Thrown when the options, strings input or approved packages are invalid.</exception>
    /// <exception cref="InvalidArtifactRenderContract">The Scene contains conversion errors.</exception>
    public static ArtifactRenderProfile CreateProfile(
        string applicationName,
        CratisRenderingOptions options,
        SceneApplication? scene,
        IReadOnlyDictionary<string, string>? stringsFiles,
        string? defaultLocale,
        ApprovedPackageSet? approvedPackages,
        bool usesPrimeReact) =>
        CreateProfile(applicationName, options, scene, stringsFiles, defaultLocale, approvedPackages, usesPrimeReact, Dependencies);

    /// <summary>
    /// Creates the complete immutable target profile for an explicit scaffold profile version.
    /// </summary>
    /// <param name="applicationName">The semantic application name used for persistent stores.</param>
    /// <param name="options">The explicit project and root namespace choices.</param>
    /// <param name="scene">The optional composed Scene.</param>
    /// <param name="stringsFiles">Relative file names and original contents of companion .strings files, or null for no catalog.</param>
    /// <param name="defaultLocale">The locale required to contain every referenced message key.</param>
    /// <param name="approvedPackages">The custom runtime packages the application approved, or null for none.</param>
    /// <param name="usesPrimeReact">Whether the ui profile lists <c language="text">PrimeReact</c>.</param>
    /// <param name="scaffoldProfileVersion">The scaffold profile version, "3" or "4", or null for the version 3 default.</param>
    /// <returns>The immutable Cratis render profile.</returns>
    /// <remarks>
    /// Version 3 targets net10.0 and stays the default. Version 4 targets net11.0 and is used only when "4" is passed.
    /// The created profile records its version, so the artifact render planner admits it and a plan requesting the same version accepts it.
    /// </remarks>
    /// <exception cref="InvalidCratisBackendApplicationScaffold">Thrown when the scaffold profile version is not supported, or the options, strings input or approved packages are invalid.</exception>
    /// <exception cref="InvalidArtifactRenderContract">The Scene contains conversion errors.</exception>
    public static ArtifactRenderProfile CreateProfile(
        string applicationName,
        CratisRenderingOptions options,
        SceneApplication? scene,
        IReadOnlyDictionary<string, string>? stringsFiles,
        string? defaultLocale,
        ApprovedPackageSet? approvedPackages,
        bool usesPrimeReact,
        string? scaffoldProfileVersion)
        => CreateProfile(applicationName, options, scene, stringsFiles, defaultLocale, approvedPackages, usesPrimeReact, RequireScaffoldProfile(scaffoldProfileVersion));

    /// <summary>
    /// Creates a render profile whose catalog honors the compiled source's default locale declaration, if any.
    /// </summary>
    /// <param name="application">The merged syntax from the same model compilation.</param>
    /// <param name="applicationName">The semantic application name used for persistent stores.</param>
    /// <param name="options">The explicit project and root namespace choices.</param>
    /// <param name="scene">The optional composed Scene.</param>
    /// <param name="stringsFiles">Relative file names and original contents of companion .strings files, or null for no catalog.</param>
    /// <param name="defaultLocale">The host default, if supplied. It must agree with any model declaration.</param>
    /// <param name="approvedPackages">The custom runtime packages the application approved, or null for none.</param>
    /// <param name="usesPrimeReact">Whether the ui profile lists PrimeReact, inferred from the Scene when omitted.</param>
    /// <param name="scaffoldProfileVersion">The scaffold profile version, or null for the default.</param>
    /// <returns>The immutable Cratis render profile.</returns>
    /// <exception cref="ModelDefaultLocaleRefused">The declared locale has no catalog or conflicts with the host default.</exception>
    /// <exception cref="InvalidCratisBackendApplicationScaffold">The scaffold options, strings input or approved packages are invalid.</exception>
    /// <exception cref="InvalidArtifactRenderContract">The Scene contains conversion errors.</exception>
    public static ArtifactRenderProfile CreateProfile(
        ApplicationSyntax application,
        string applicationName,
        CratisRenderingOptions options,
        SceneApplication? scene = null,
        IReadOnlyDictionary<string, string>? stringsFiles = null,
        string? defaultLocale = null,
        ApprovedPackageSet? approvedPackages = null,
        bool? usesPrimeReact = null,
        string? scaffoldProfileVersion = null) =>
        CreateProfile(
            applicationName,
            options,
            scene,
            stringsFiles,
            defaultLocale,
            approvedPackages,
            usesPrimeReact ?? ListsPrimeReact(scene?.UiProfiles.SelectMany(profile => profile.Packages)),
            RequireScaffoldProfile(scaffoldProfileVersion),
            application);

    internal static ArtifactRenderProfile CreateProfile(
        string applicationName,
        CratisRenderingOptions options,
        SceneApplication? scene,
        IReadOnlyDictionary<string, string>? stringsFiles,
        string? defaultLocale,
        ApprovedPackageSet? approvedPackages,
        bool usesPrimeReact,
        CratisBackendApplicationScaffoldProfile scaffoldProfile,
        ApplicationSyntax? application = null)
    {
        if (options is null)
        {
            throw new InvalidCratisBackendApplicationScaffold("Cratis rendering requires explicit project and root namespace options.");
        }

        if (!ArtifactFileHeader.IsValid(options.FileHeader))
        {
            throw new InvalidCratisBackendApplicationScaffold("Every file header line must be non-null plain text without line breaks, control, private-use or bidirectional formatting characters.");
        }

        RequireValidScene(scene);

        var request = CratisBackendApplicationScaffoldRequest.Create(
            applicationName,
            options.ProjectName,
            options.RootNamespace,
            scaffoldProfile);
        if (approvedPackages is { IsEmpty: false })
        {
            request = request.WithApprovedPackages(approvedPackages);
        }

        if (usesPrimeReact)
        {
            request = request.WithPrimeReact();
        }

        if (options.RepositoryRoot)
        {
            request = request.WithRepositoryRoot();
        }

        var backend = new CratisBackendApplicationScaffold().Create(request);
        var frontend = new CratisFrontendApplicationScaffold().Create(request);
        var composed = ComposedSceneInputs(scene, scaffoldProfile);
        if (application?.DefaultLocale is null && (stringsFiles is null) != (defaultLocale is null))
        {
            throw new InvalidCratisBackendApplicationScaffold("Both strings files and a default locale are required together.");
        }

        var strings = stringsFiles is null && application?.DefaultLocale is null ? Enumerable.Empty<ArtifactRenderInput>() :
            [StringsCatalogInput.Create(stringsFiles ?? ImmutableDictionary<string, string>.Empty, defaultLocale, application)];
        var inputs = backend
            .Concat(frontend)
            .Concat(composed)
            .Concat(strings.Concat(CratisStrictProfileInput.Create(options.Strict)))
            .OrderBy(input => input.Name, StringComparer.Ordinal)
            .ToImmutableArray();

        var profile = SignedForwardedIdentityInput.With(ArtifactRenderProfile.Create(TargetId, TargetVersion, RendererId, RendererVersion, inputs), options.SignedForwardedIdentity);
        return FileHeaderInput.With(ServiceLayoutInput.With(profile, options), options.FileHeader);
    }

    static CratisBackendApplicationScaffoldProfile RequireScaffoldProfile(string? version) =>
        CratisBackendApplicationScaffoldProfile.ForVersion(version) ?? throw new InvalidCratisBackendApplicationScaffold(
            $"The scaffold profile version '{version}' is not supported. Supported versions are {string.Join(", ", CratisBackendApplicationScaffoldProfile.SupportedVersions.Select(version => $"'{version}'"))}.");

    static void RequireValidScene(SceneApplication? scene)
    {
        if (scene is null)
        {
            return;
        }

        var errors = scene.ConversionDiagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length > 0)
        {
            throw new InvalidArtifactRenderContract(string.Join(Environment.NewLine, errors.Select(error => $"{error.Code}: {error.Message}")));
        }

        SceneRuntimeAdmission.RequireSupported(scene);
    }

    static ArtifactRenderInput[] ComposedSceneInputs(SceneApplication? scene, CratisBackendApplicationScaffoldProfile scaffoldProfile)
        => scene is null
            ? []
            :
            [
                CratisArtifactRenderInput.CreateText(
                    SceneCompositionInput.RelativePath,
                    scaffoldProfile.CratisPackageVersion,
                    CanonicalSceneJson.Serialize(scene))
            ];
}
