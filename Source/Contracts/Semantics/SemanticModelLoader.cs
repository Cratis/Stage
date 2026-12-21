// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Cratis.Screenplay;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Files;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Screenplay.Syntax.Specifications;
using Cratis.Screenplay.Workspaces;

namespace Cratis.Stage.Contracts.Semantics;

/// <summary>
/// The compiled executable model and its partially admitted execution plan.
/// </summary>
/// <param name="Model">The executable semantic model.</param>
/// <param name="Plan">The execution plan.</param>
/// <remarks>Added attachment collections use the collection's reference equality in record comparisons.</remarks>
public sealed record LoadedSemanticModel(ExecutableSemanticModel Model, SemanticExecutionPlan Plan)
{
    /// <summary>
    /// Gets the received ESM document whose bytes, revision and wire versions identify this render; null for compiled sources.
    /// </summary>
    public UnknownPreservingSemanticDocument? ReceivedDocument { get; init; }

    /// <summary>
    /// Gets the source-bound specification origins from the compilation.
    /// </summary>
    public ImmutableDictionary<SemanticId, EffectiveSpecification> SpecificationOrigins { get; init; } = [];

    /// <summary>Gets the source positions of the lifecycle examples recovered from Screenplay syntax.</summary>
    public ImmutableDictionary<LifecycleExampleIdentity, SourceLocation> LifecycleExampleOrigins { get; init; } = [];

    /// <summary>Gets the actual typed address assignments retained from this compilation's identity catalog.</summary>
    public ImmutableArray<SemanticIdentityAssignment> SemanticIdentities { get; init; } = [];

    /// <summary>Gets the authoritative immutable compiler catalog, including native legacy-bootstrap resolution.</summary>
    public SemanticIdentityCatalog? IdentityCatalog { get; init; }

    /// <summary>Requirements emitted by the compilation.</summary>
    public ImmutableArray<SemanticImplementationRequirement> ImplementationRequirements { get; init; } = [];

    /// <summary>Wrapper-ready context descriptors from the same compilation as <see cref="Model"/>.</summary>
    public ImmutableArray<SemanticTypedContextDescriptor> TypedContextDescriptors { get; init; } = [];

    /// <summary>Resolved inline and file bodies keyed by requirement identity.</summary>
    public ImmutableDictionary<string, string> ImplementationContents { get; init; } = [];

    /// <summary>Warnings from the attachment loader, including PLAY043x reasons for refused files.</summary>
    public ImmutableArray<Diagnostic> AttachmentDiagnostics { get; init; } = [];

    /// <summary>
    /// Gets the whole-application assessment of the model root's admitted release revisions.
    /// </summary>
    public ReleaseBaselineAssessment ReleaseBaseline { get; init; } = ReleaseBaselineAssessment.NotSupplied;

    /// <summary>
    /// Gets the realization metadata of the application - its identity providers, personas and onboarding - which the executable model does not carry.
    /// </summary>
    public ApplicationRealization Realization { get; init; } = ApplicationRealization.None;

    /// <summary>
    /// Gets binary assets attached independently of the semantic model and its revision.
    /// </summary>
    public ModelAssets ModelAssets { get; init; } = ModelAssets.None;

    /// <summary>
    /// Gets the explicitly passive read models retained from the same compilation, outside portable ESM bytes.
    /// </summary>
    public ImmutableHashSet<SemanticId> PassiveReadModels { get; init; } = [];

    /// <summary>
    /// Gets the diagnostics from loading the semantic model.
    /// </summary>
    public ImmutableArray<SemanticModelLoadDiagnostic> Diagnostics { get; init; } = [];

    /// <summary>
    /// Gets non-blocking compiler diagnostics, including information and warnings.
    /// </summary>
    public ImmutableArray<SemanticModelLoadDiagnostic> Notes => [.. Diagnostics.Where(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error)];

    /// <summary>
    /// Gets the specifications Screenplay refused and left out of the model. Always empty unless the load allowed refused specifications.
    /// </summary>
    public ImmutableArray<RefusedSpecification> RefusedSpecifications { get; init; } = [];

    internal (string Root, ImmutableDictionary<DocumentId, string> Documents)? SourceOrigin { get; init; }

    internal ModelLocaleSource? LocaleSource { get; init; }

    /// <summary>
    /// Selects the refused specifications that fall inside the given scopes.
    /// </summary>
    /// <param name="scopes">The application, module, feature, slice or specification identities; empty selects every refusal.</param>
    /// <returns>The refused specifications inside the scopes.</returns>
    public ImmutableArray<RefusedSpecification> RefusalsFor(IReadOnlyCollection<SemanticId> scopes) => SpecificationRefusals.Selected(this, scopes);
}

/// <summary>
/// Describes a diagnostic from semantic model loading or compilation.
/// </summary>
/// <param name="Code">The stable STAGE-PLAN or original PLAY code.</param>
/// <param name="Message">The failure details.</param>
/// <param name="Source">The root-relative file and location, if available.</param>
public sealed record SemanticModelLoadDiagnostic(string Code, string Message, string? Source = null)
{
    /// <summary>
    /// Gets the diagnostic severity, defaulting to error.
    /// </summary>
    public DiagnosticSeverity Severity { get; init; } = DiagnosticSeverity.Error;
}

/// <summary>
/// Carries either a loaded executable model or loading diagnostics.
/// </summary>
/// <param name="Loaded">The executable model, absent on failure.</param>
/// <param name="Diagnostics">The typed loading diagnostics.</param>
public sealed record SemanticModelLoadResult(LoadedSemanticModel? Loaded, ImmutableArray<SemanticModelLoadDiagnostic> Diagnostics)
{
    /// <summary>
    /// Gets whether loading and execution-plan admission succeeded.
    /// </summary>
    public bool Success => Loaded is not null;

    /// <summary>
    /// Gets non-blocking diagnostics, whether loading succeeded or failed.
    /// </summary>
    public ImmutableArray<SemanticModelLoadDiagnostic> Notes => [.. Diagnostics.Where(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error)];

    /// <summary>
    /// Gets blocking loading and compiler diagnostics in their original order.
    /// </summary>
    public ImmutableArray<SemanticModelLoadDiagnostic> Errors => [.. Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)];
}

/// <summary>
/// Loads portable Screenplay semantic execution from files and folders of source documents.
/// </summary>
public static partial class SemanticModelLoader
{
    /// <summary>
    /// Compiles a Screenplay source set and optional authoritative identity catalog.
    /// </summary>
    /// <param name="path">A .play file or a folder searched recursively for .play sources. For a single file, its parent directory is the attachment root.</param>
    /// <param name="catalogPath">An optional canonical Screenplay identity catalog or persisted MCP identity-state JSON file. Bare catalog document keys match the UTF-8 hex encoding of relative .play paths.</param>
    /// <remarks>Preserve the application name, root-relative source paths, and catalog to retain semantic identities.</remarks>
    /// <returns>The executable model and plan.</returns>
    /// <exception cref="InvalidSemanticModel">Input is absent, malformed, or not executable.</exception>
    public static Task<LoadedSemanticModel> LoadFromPathAsync(string path, string? catalogPath = null) => LoadFromPathAsync(path, catalogPath, null);

    /// <summary>
    /// Compiles a source set using an explicit application name when supplied.
    /// </summary>
    /// <param name="path">A .play file or directory.</param>
    /// <param name="catalogPath">An optional authoritative identity catalog.</param>
    /// <param name="applicationName">The application name; defaults to the folder or file name.</param>
    /// <returns>The executable model and plan.</returns>
    /// <exception cref="InvalidSemanticModel">The source cannot compile into an executable plan.</exception>
    public static Task<LoadedSemanticModel> LoadFromPathAsync(string path, string? catalogPath, string? applicationName) =>
        LoadFromPathAsync(path, catalogPath, applicationName, false);

    /// <summary>
    /// Compiles a deduplicated union of files and folders under a stable root without throwing for expected failures.
    /// </summary>
    /// <param name="root">The identity and attachment root.</param>
    /// <param name="paths">Absolute or root-relative files or folders; empty selects the whole root.</param>
    /// <param name="catalogPath">An optional absolute or root-relative authoritative identity catalog.</param>
    /// <param name="applicationName">The explicit semantic application name.</param>
    /// <param name="cancellationToken">Cancellation of source reads and compilation.</param>
    /// <returns>The loaded executable model or typed diagnostics.</returns>
    /// <exception cref="OperationCanceledException">Loading was canceled.</exception>
    public static async Task<SemanticModelLoadResult> LoadAsync(string root, ImmutableArray<string> paths, string? catalogPath, string applicationName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string[] files;
        try
        {
            root = Path.GetFullPath(root);
            var diagnostics = new List<SemanticModelLoadDiagnostic>();
            files = Discover(root, paths, diagnostics);
            if (diagnostics.Count > 0) return new(null, [.. diagnostics.Distinct()]);
            if (files.Length == 0) return Failure("STAGE-PLAN-002", "No .play files were found.");
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            return Failure("STAGE-PLAN-001", exception.Message);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Failure("STAGE-PLAN-005", exception.Message);
        }
        SemanticIdentityCatalog catalog;
        var documents = new List<SemanticSourceDocument>();
        try
        {
            var catalogResult = await ReadCatalog(root, catalogPath, applicationName, cancellationToken);
            if (catalogResult.Catalog is null) return new(null, [catalogResult.Error!]);
            catalog = catalogResult.Catalog;
            if (catalogResult.State is not null && IsRootIdentityPath(root, catalogPath!))
            {
                return LoadModelRoot(root, files, NamedFiles(root, paths), applicationName, cancellationToken);
            }
            foreach (var file in files)
            {
                var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                var mapping = catalogResult.State?.Documents.SingleOrDefault(document => document.Path.Value == relative);
                var key = mapping?.StableKey ?? Convert.ToHexString(Encoding.UTF8.GetBytes(relative));
                try
                {
                    documents.Add(SemanticSourceDocument.Create(mapping?.Id ?? catalog.ResolveDocument(key), key, relative, await File.ReadAllTextAsync(file, cancellationToken)));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    return Failure("STAGE-PLAN-005", exception.Message, relative);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Failure("STAGE-PLAN-005", exception.Message);
        }

        try
        {
            return Compile(new(root, files), applicationName, catalog, [.. documents], cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Failure("STAGE-PLAN-005", exception.Message);
        }
    }

    static string[] Discover(string root, ImmutableArray<string> paths, List<SemanticModelLoadDiagnostic> diagnostics)
    {
        var files = new List<string>();
        foreach (var path in (paths.IsDefaultOrEmpty ? [root] : paths).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var fullPath = Path.GetFullPath(path, root);
            var relative = Path.GetRelativePath(root, fullPath).Replace('\\', '/');
            if (relative == ".." || relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            {
                diagnostics.Add(new("STAGE-PLAN-001", "A source must be under the supplied root.", relative));
            }
            else if (ContainsSourceLink(root, path))
            {
                diagnostics.Add(new("STAGE-PLAN-001", "Source paths under the supplied root must not contain links or reparse points.", relative));
            }
            else if (Directory.Exists(fullPath))
            {
                AddFolderFiles(root, fullPath, files, diagnostics);
            }
            else if (File.Exists(fullPath) && string.Equals(Path.GetExtension(fullPath), ".play", StringComparison.OrdinalIgnoreCase))
            {
                files.Add(fullPath);
            }
            else
            {
                diagnostics.Add(new("STAGE-PLAN-001", "Supply an existing .play file or a directory containing .play files.", relative));
            }
        }

        return [.. files.Distinct(StringComparer.Ordinal).OrderBy(file => Path.GetRelativePath(root, file).Replace('\\', '/'), StringComparer.Ordinal)];
    }

    static void AddFolderFiles(string root, string folder, List<string> files, List<SemanticModelLoadDiagnostic> diagnostics)
    {
        var relative = Path.GetRelativePath(root, folder).Replace('\\', '/');
        try
        {
            if (ContainsSourceLink(root, folder))
            {
                diagnostics.Add(new("STAGE-PLAN-001", "Source directories under the supplied root must not contain links or reparse points.", relative));
                return;
            }
            foreach (var entry in Directory.GetFileSystemEntries(folder).Order(StringComparer.Ordinal))
            {
                if (ContainsSourceLink(root, entry))
                {
                    diagnostics.Add(new("STAGE-PLAN-001", "Source paths under the supplied root must not contain links or reparse points.", Path.GetRelativePath(root, entry).Replace('\\', '/')));
                }
                else if (Directory.Exists(entry))
                {
                    AddFolderFiles(root, entry, files, diagnostics);
                }
                else if (entry.EndsWith(".play", OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                {
                    files.Add(entry);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(new("STAGE-PLAN-005", exception.Message, relative));
        }
    }

    static bool ContainsSourceLink(string root, string path)
    {
        var pathRoot = Path.GetPathRoot(path)!;
        var current = Path.IsPathFullyQualified(path) ? pathRoot : root;
        if (!Path.IsPathFullyQualified(path) && Path.IsPathRooted(path) && Path.EndsInDirectorySeparator(pathRoot)) current = Path.GetPathRoot(root)!;
        var segments = path[pathRoot.Length..];

        // Inspect each segment before a later '..' can remove it. Root and its ancestors are trusted.
        foreach (var segment in segments.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.GetFullPath(Path.Combine(current, segment));
            var relative = Path.GetRelativePath(root, current).Replace('\\', '/');
            if (string.Equals(relative, ".", StringComparison.Ordinal) || string.Equals(relative, "..", StringComparison.Ordinal) || relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative)) continue;
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.LinkTarget is not null || (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint))) return true;
        }

        return false;
    }

    static async Task<(SemanticIdentityCatalog? Catalog, PersistedIdentityState? State, SemanticModelLoadDiagnostic? Error)> ReadCatalog(string root, string? path, string name, CancellationToken cancellationToken)
    {
        if (path is null) return (SemanticIdentityCatalog.Empty(ApplicationIdentity.Create(name)), null, null);
        var relative = path.Replace('\\', '/');
        try
        {
            var fullPath = Path.GetFullPath(path, root);
            relative = Path.GetRelativePath(root, fullPath).Replace('\\', '/');
            var catalog = DeserializeCatalog(await File.ReadAllBytesAsync(fullPath, cancellationToken), out var state);
            return (catalog, state, null);
        }
        catch (Exception exception) when (exception is JsonException or InvalidSemanticContract or InvalidPersistedIdentityState or FormatException or ArgumentException or NotSupportedException)
        {
            return (null, null, new("STAGE-PLAN-006", exception.Message, relative));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return (null, null, new("STAGE-PLAN-005", exception.Message, relative));
        }
    }

    static SemanticModelLoadResult Compile(PhysicalSources sources, string name, SemanticIdentityCatalog catalog, ImmutableArray<SemanticSourceDocument> documents, CancellationToken cancellationToken, bool allowRefusedSpecifications = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var attachments = AttachmentFiles.Load(sources.Root, documents);
        var documentSet = SemanticDocumentSet.Create(documents, catalog, attachments.Contents);
        var compiled = new SemanticModelCompiler().Compile(name, documentSet);
        return FinishCompilation(
            compiled,
            attachments.Diagnostics,
            Executable(compiled, allowRefusedSpecifications) is { } executable ? StageReleaseBaseline.Check(executable, ReleaseBaselineStore.Read(sources.Root, catalog.Application)) : ReleaseBaselineAssessment.NotSupplied,
            cancellationToken,
            sources,
            allowRefusedSpecifications);
    }

    static IEnumerable<string> NamedFiles(string root, ImmutableArray<string> paths) =>
        paths.IsDefaultOrEmpty ? [] : paths.Select(path => Path.GetFullPath(path, root)).Where(File.Exists);

    static SemanticModelLoadResult Failure(string code, string message, string? source = null) => new(null, [new(code, message, source)]);
}
