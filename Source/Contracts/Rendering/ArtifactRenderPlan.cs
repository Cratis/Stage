// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Rendering.Model;

namespace Cratis.Stage.Contracts.Rendering;

/// <summary>
/// Defines artifact-plan diagnostic severity.
/// </summary>
public enum ArtifactRenderDiagnosticSeverity
{
    /// <summary>
    /// An unknown severity. Unknown values are never admitted.
    /// </summary>
    Unknown = -1,

    /// <summary>
    /// Informational target or artifact detail.
    /// </summary>
    Information = 0,

    /// <summary>
    /// A non-blocking render concern.
    /// </summary>
    Warning = 1,

    /// <summary>
    /// A blocking render failure.
    /// </summary>
    Error = 2
}

/// <summary>
/// Defines the content carried by a planned artifact.
/// </summary>
public enum PlannedArtifactKind
{
    /// <summary>
    /// An unknown kind. Unknown values are never admitted.
    /// </summary>
    Unknown = -1,

    /// <summary>
    /// UTF-8 text normalized to LF without a byte-order mark.
    /// </summary>
    Text = 0,

    /// <summary>
    /// Opaque binary bytes.
    /// </summary>
    Binary = 1
}

/// <summary>
/// Represents one typed artifact-planning diagnostic.
/// </summary>
/// <param name="Code">The stable target-owned diagnostic code.</param>
/// <param name="Severity">The severity.</param>
/// <param name="Message">Human-readable details.</param>
/// <param name="Artifact">The related semantic artifact, or a default identity for an application-wide diagnostic.</param>
public sealed record ArtifactRenderDiagnostic(
    string Code,
    ArtifactRenderDiagnosticSeverity Severity,
    string Message,
    SemanticId Artifact)
{
    /// <summary>
    /// Gets the slices that reference the artifact, for a diagnostic raised for an event artifact; empty when the diagnostic is not about an event or no slice is known.
    /// </summary>
    public ImmutableArray<SemanticId> ReferencingSlices { get; init; } = [];

    /// <summary>Gets the authored position when it was recoverable from source.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SourceLocation? Source { get; init; }

    internal BodyCompilerDiagnostic? WorkerDiagnostic { get; init; }
}

/// <summary>
/// Represents one immutable normalized target artifact.
/// </summary>
public sealed class PlannedArtifact
{
    PlannedArtifact(PlannedArtifactKind kind, string relativePath, ImmutableArray<byte> bytes, string sha256)
    {
        Kind = kind;
        RelativePath = relativePath;
        Bytes = bytes;
        Sha256 = sha256;
    }

    /// <summary>
    /// Gets the content kind.
    /// </summary>
    public PlannedArtifactKind Kind { get; }

    /// <summary>
    /// Gets the normalized slash-separated relative path.
    /// </summary>
    public string RelativePath { get; }

    /// <summary>
    /// Gets the exact artifact bytes.
    /// </summary>
    public ImmutableArray<byte> Bytes { get; }

    /// <summary>
    /// Gets the lowercase SHA-256 of <see cref="Bytes"/>.
    /// </summary>
    public string Sha256 { get; }

    /// <summary>
    /// Gets the sorted, distinct semantic identities realized by this artifact. Scaffold artifacts have no sources.
    /// </summary>
    public ImmutableArray<SemanticId> Sources { get; init; } = [];

    /// <summary>
    /// Gets the applied header input's SHA-256, or null when Stage has not applied a header.
    /// Preserve this marker when reconstructing already headed artifacts; it does not contribute to output digests.
    /// </summary>
    public string? AppliedFileHeaderSha256 { get; init; }

    /// <summary>
    /// Creates, normalizes, encodes, and hashes one text artifact.
    /// </summary>
    /// <param name="relativePath">The portable relative path.</param>
    /// <param name="content">The text content.</param>
    /// <returns>The planned artifact.</returns>
    /// <exception cref="InvalidArtifactRenderContract">The path, content or a semantic source is not a valid artifact contract.</exception>
    public static PlannedArtifact CreateText(string relativePath, string content)
    {
        if (content is null)
        {
            throw new InvalidArtifactRenderContract("Artifact text cannot be null.");
        }

        var normalized = content.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        return Create(PlannedArtifactKind.Text, relativePath, [.. new UTF8Encoding(false).GetBytes(normalized)]);
    }

    /// <summary>
    /// Creates and hashes one text artifact with its semantic sources.
    /// </summary>
    /// <param name="relativePath">The portable relative path.</param>
    /// <param name="content">The text content.</param>
    /// <param name="sources">The semantic identities realized by this artifact.</param>
    /// <returns>The planned artifact.</returns>
    /// <exception cref="InvalidArtifactRenderContract">The path, content or a semantic source is not a valid artifact contract.</exception>
    public static PlannedArtifact CreateText(string relativePath, string content, ImmutableArray<SemanticId> sources) =>
        CreateText(relativePath, content).WithSources(sources);

    /// <summary>
    /// Creates and hashes one text artifact from exact UTF-8 bytes, without normalizing line endings. Prerelease.
    /// Use it when authored spans must keep their original bytes; <see cref="CreateText(string, string)"/> keeps its LF contract.
    /// </summary>
    /// <param name="relativePath">The portable relative path.</param>
    /// <param name="utf8">The exact UTF-8 bytes. A leading byte order mark and invalid UTF-8 are rejected.</param>
    /// <returns>The planned artifact.</returns>
    /// <exception cref="InvalidArtifactRenderContract">The path or bytes are not a valid artifact contract.</exception>
    public static PlannedArtifact CreateVerbatimText(string relativePath, ImmutableArray<byte> utf8)
    {
        if (utf8.IsDefault)
        {
            throw new InvalidArtifactRenderContract("Artifact text bytes cannot be default.");
        }

        var span = utf8.AsSpan();
        if (span.StartsWith(Encoding.UTF8.Preamble))
        {
            throw new InvalidArtifactRenderContract("Artifact text bytes cannot start with a byte order mark.");
        }

        try
        {
            new UTF8Encoding(false, true).GetCharCount(span);
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidArtifactRenderContract("Artifact text bytes are not valid UTF-8.");
        }

        return Create(PlannedArtifactKind.Text, relativePath, utf8);
    }

    /// <summary>
    /// Creates and hashes one text artifact from exact UTF-8 bytes with its semantic sources. Prerelease.
    /// </summary>
    /// <param name="relativePath">The portable relative path.</param>
    /// <param name="utf8">The exact UTF-8 bytes.</param>
    /// <param name="sources">The semantic identities realized by this artifact.</param>
    /// <returns>The planned artifact.</returns>
    /// <exception cref="InvalidArtifactRenderContract">The path, bytes or a semantic source is not a valid artifact contract.</exception>
    public static PlannedArtifact CreateVerbatimText(string relativePath, ImmutableArray<byte> utf8, ImmutableArray<SemanticId> sources) =>
        CreateVerbatimText(relativePath, utf8).WithSources(sources);

    /// <summary>
    /// Creates, normalizes, and hashes one binary artifact.
    /// </summary>
    /// <param name="relativePath">The portable relative path.</param>
    /// <param name="bytes">The exact bytes.</param>
    /// <returns>The planned artifact.</returns>
    public static PlannedArtifact CreateBinary(string relativePath, ImmutableArray<byte> bytes) =>
        Create(PlannedArtifactKind.Binary, relativePath, bytes);

    /// <summary>
    /// Creates and hashes one binary artifact with its semantic sources.
    /// </summary>
    /// <param name="relativePath">The portable relative path.</param>
    /// <param name="bytes">The exact bytes.</param>
    /// <param name="sources">The semantic identities realized by this artifact.</param>
    /// <returns>The planned artifact.</returns>
    /// <exception cref="InvalidArtifactRenderContract">The path, content or a semantic source is not a valid artifact contract.</exception>
    public static PlannedArtifact CreateBinary(string relativePath, ImmutableArray<byte> bytes, ImmutableArray<SemanticId> sources) =>
        CreateBinary(relativePath, bytes).WithSources(sources);

    /// <summary>
    /// Creates a relocated artifact, preserving its content, semantic sources and applied file header.
    /// </summary>
    /// <param name="relativePath">The new normalized destination-relative path.</param>
    /// <returns>The artifact at the validated destination path.</returns>
    /// <exception cref="InvalidArtifactRenderContract">The destination path is not valid.</exception>
    public PlannedArtifact WithRelativePath(string relativePath) => new(Kind, NormalizePath(relativePath), Bytes, Sha256)
    {
        Sources = Sources,
        AppliedFileHeaderSha256 = AppliedFileHeaderSha256
    };

    internal static ImmutableArray<SemanticId> NormalizeSources(ImmutableArray<SemanticId> sources)
    {
        if (sources.IsDefault || sources.Any(_ => !_.IsSet))
        {
            throw new InvalidArtifactRenderContract("Artifact semantic sources must be set identities.");
        }

        return [.. sources.Distinct().OrderBy(_ => _.ToString(), StringComparer.Ordinal)];
    }

    internal static PlannedArtifact Create(PlannedArtifactKind kind, string relativePath, ImmutableArray<byte> bytes)
    {
        var normalized = NormalizePath(relativePath);
        if (!Enum.IsDefined(kind) || kind == PlannedArtifactKind.Unknown || bytes.IsDefault)
        {
            throw new InvalidArtifactRenderContract($"Artifact '{normalized}' kind or bytes are malformed.");
        }

        var hash = Convert.ToHexString(SHA256.HashData(bytes.AsSpan())).ToLowerInvariant();
        return new(kind, normalized, bytes, hash);
    }

    internal static string NormalizePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new InvalidArtifactRenderContract("An artifact path cannot be empty.");
        }

        var normalized = relativePath.Replace('\\', '/');
        if (normalized.StartsWith('/') || (normalized.Length >= 2 && char.IsAsciiLetter(normalized[0]) && normalized[1] == ':'))
        {
            throw new InvalidArtifactRenderContract($"Artifact path '{relativePath}' must be relative.");
        }

        var segments = normalized.Split('/');
        if (segments.Any(_ => string.IsNullOrEmpty(_) || string.Equals(_, ".", StringComparison.Ordinal) || string.Equals(_, "..", StringComparison.Ordinal)))
        {
            throw new InvalidArtifactRenderContract($"Artifact path '{relativePath}' contains empty, current-directory, or traversal segments.");
        }

        return normalized;
    }

    internal PlannedArtifact WithFileHeader(ArtifactRenderInput input) => new(Kind, RelativePath, Bytes, Sha256)
    {
        Sources = Sources,
        AppliedFileHeaderSha256 = input.Sha256
    };

    internal PlannedArtifact CopyFileHeaderFrom(PlannedArtifact artifact) => new(Kind, RelativePath, Bytes, Sha256)
    {
        Sources = Sources,
        AppliedFileHeaderSha256 = artifact.AppliedFileHeaderSha256
    };

    internal PlannedArtifact WithSources(ImmutableArray<SemanticId> sources) => new(Kind, RelativePath, Bytes, Sha256)
    {
        Sources = NormalizeSources(sources),
        AppliedFileHeaderSha256 = AppliedFileHeaderSha256
    };
}

/// <summary>
/// Represents a complete deterministic artifact plan before publication.
/// </summary>
public sealed partial class ArtifactRenderPlan
{
    /// <summary>
    /// The current artifact-plan schema version.
    /// </summary>
    public const string CurrentSchemaVersion = "1";

    ArtifactRenderPlan(
        string target,
        string targetVersion,
        string renderer,
        string rendererVersion,
        string applicationName,
        SemanticRevision semanticRevision,
        ImmutableArray<PlannedArtifact> artifacts,
        ImmutableArray<ArtifactRenderDiagnostic> diagnostics,
        ImmutableArray<ArtifactImplementationGap> implementationGaps,
        ImmutableArray<ArtifactRenderRefusal> refusals,
        ImmutableArray<ArtifactRemoval> requiredRemovals)
    {
        Target = target;
        TargetVersion = targetVersion;
        Renderer = renderer;
        RendererVersion = rendererVersion;
        ApplicationName = applicationName;
        SemanticRevision = semanticRevision;
        Artifacts = artifacts;
        Diagnostics = diagnostics;
        ImplementationGaps = implementationGaps;
        Refusals = refusals;
        RequiredRemovals = requiredRemovals;
    }

    /// <summary>
    /// Gets the artifact-plan schema version.
    /// </summary>
    public string SchemaVersion => CurrentSchemaVersion;

    /// <summary>
    /// Gets the target identity.
    /// </summary>
    public string Target { get; }

    /// <summary>
    /// Gets the exact target profile version.
    /// </summary>
    public string TargetVersion { get; }

    /// <summary>
    /// Gets the renderer identity.
    /// </summary>
    public string Renderer { get; }

    /// <summary>
    /// Gets the exact renderer version.
    /// </summary>
    public string RendererVersion { get; }

    /// <summary>
    /// Gets the application name independent of publication destination.
    /// </summary>
    public string ApplicationName { get; }

    /// <summary>
    /// Gets the exact semantic revision rendered.
    /// </summary>
    public SemanticRevision SemanticRevision { get; }

    /// <summary>
    /// Gets the primary requested scope. Scope is selection metadata and does not contribute to the output-only digest.
    /// </summary>
    public ArtifactRenderScope Scope { get; init; } = null!;

    /// <summary>
    /// Gets the additional requested scopes whose union was planned, without contributing to the output-only digest.
    /// </summary>
    public ImmutableArray<ArtifactRenderScope> AdditionalScopes { get; init; } = [];

    /// <summary>
    /// Gets artifacts in ordinal relative-path order.
    /// </summary>
    public ImmutableArray<PlannedArtifact> Artifacts { get; }

    /// <summary>
    /// Gets diagnostics in deterministic input order.
    /// </summary>
    public ImmutableArray<ArtifactRenderDiagnostic> Diagnostics { get; }

    /// <summary>
    /// Gets implementation gaps in ordinal requirement-identity order. Empty preserves the original digest format.
    /// </summary>
    public ImmutableArray<ArtifactImplementationGap> ImplementationGaps { get; }

    /// <summary>
    /// Gets the output-only SHA-256 digest, excluding the semantic revision.
    /// </summary>
    public string Digest => InlineInputDigest(ExclusionsDigest(InventoryDigest(AcceptanceDigest(ComputeDigest(Target, TargetVersion, Renderer, RendererVersion, ApplicationName, Artifacts, Diagnostics, ImplementationGaps, Refusals, RequiredRemovals)))));

    /// <summary>
    /// Gets omitted artifacts in ordinal semantic-identity order.
    /// </summary>
    public ImmutableArray<ArtifactRenderRefusal> Refusals { get; }

    /// <summary>
    /// Gets the distinct rendering outcome. Plans with implementation gaps are partial even without errors.
    /// </summary>
    public ArtifactRenderOutcome Outcome
    {
        get
        {
            if (_generationDiagnostics.HasValue && !CanPublishArtifacts) return ArtifactRenderOutcome.Refused;
            if (Inventory is not null) return Inventory.Outcome == ArtifactRenderOutcome.Complete && !PlanEvidence.IsEmpty ? ArtifactRenderOutcome.Degraded : Inventory.Outcome;
            if (!Degradations.IsEmpty || !PlanEvidence.IsEmpty) return ArtifactRenderOutcome.Degraded;
            if (!ImplementationGaps.IsEmpty) return ArtifactRenderOutcome.Partial;
            if (Success) return ArtifactRenderOutcome.Complete;
            return !Refusals.IsEmpty && !Artifacts.IsEmpty ? ArtifactRenderOutcome.Partial : ArtifactRenderOutcome.Refused;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the plan has no error diagnostics. A successful plan can still contain implementation gaps.
    /// </summary>
    public bool Success => Diagnostics.All(_ => _.Severity != ArtifactRenderDiagnosticSeverity.Error);

    /// <summary>Gets renderer-supplied paths checked for obsolete files before scoped publication.</summary>
    internal ImmutableArray<string> PublicationWatchPaths { get; private set; } = [];

    /// <summary>
    /// Creates and validates one destination-independent artifact plan.
    /// </summary>
    /// <param name="request">The fully resolved render request.</param>
    /// <param name="artifacts">The target artifacts.</param>
    /// <param name="diagnostics">The typed diagnostics.</param>
    /// <returns>The complete deterministic plan.</returns>
    /// <exception cref="InvalidArtifactRenderContract">The path, content or a semantic source is not a valid artifact contract.</exception>
    public static ArtifactRenderPlan Create(
        ArtifactRenderRequest request,
        ImmutableArray<PlannedArtifact> artifacts,
        ImmutableArray<ArtifactRenderDiagnostic> diagnostics) => Create(request, artifacts, diagnostics, []);

    /// <summary>
    /// Creates a destination-independent plan carrying validated implementation-gap metadata.
    /// </summary>
    /// <param name="request">The fully resolved render request.</param>
    /// <param name="artifacts">The target artifacts.</param>
    /// <param name="diagnostics">The typed diagnostics.</param>
    /// <param name="implementationGaps">The implementation gaps; empty preserves the original digest.</param>
    /// <returns>The complete deterministic plan.</returns>
    /// <exception cref="InvalidArtifactRenderContract">The plan or gap metadata is malformed.</exception>
    public static ArtifactRenderPlan Create(
        ArtifactRenderRequest request,
        ImmutableArray<PlannedArtifact> artifacts,
        ImmutableArray<ArtifactRenderDiagnostic> diagnostics,
        ImmutableArray<ArtifactImplementationGap> implementationGaps) => Create(request, artifacts, diagnostics, implementationGaps, []);

    /// <summary>
    /// Creates a plan with refusals and the destination files a publisher must remove atomically with its writes.
    /// </summary>
    /// <param name="request">The resolved request.</param>
    /// <param name="artifacts">The rendered artifacts.</param>
    /// <param name="diagnostics">The original diagnostics.</param>
    /// <param name="implementationGaps">The implementation gaps.</param>
    /// <param name="refusals">The omitted artifacts and their refusal codes.</param>
    /// <param name="requiredRemovals">The required removals; empty preserves the original digest.</param>
    /// <returns>The deterministic plan.</returns>
    /// <exception cref="InvalidArtifactRenderContract">
    /// The metadata is malformed, a rendered source was refused, or a removal collides with an artifact, lacks a paired model artifact, or accompanies errors.
    /// </exception>
    public static ArtifactRenderPlan Create(
        ArtifactRenderRequest request,
        ImmutableArray<PlannedArtifact> artifacts,
        ImmutableArray<ArtifactRenderDiagnostic> diagnostics,
        ImmutableArray<ArtifactImplementationGap> implementationGaps,
        ImmutableArray<ArtifactRenderRefusal> refusals,
        ImmutableArray<ArtifactRemoval> requiredRemovals)
    {
        if (request is null || request.Model is null || request.ExecutionPlan is null || request.Profile is null || request.Scope is null ||
            request.ExecutionPlan.Revision != request.Model.Revision || !request.ReceivedDocumentMatchesModel() || !ScopeMatches(request) ||
            artifacts.IsDefault || diagnostics.IsDefault || artifacts.Any(_ => _ is null) ||
            diagnostics.Any(_ => _ is null || string.IsNullOrWhiteSpace(_.Code) || string.IsNullOrWhiteSpace(_.Message) ||
                !Enum.IsDefined(_.Severity) || _.Severity == ArtifactRenderDiagnosticSeverity.Unknown))
        {
            throw new InvalidArtifactRenderContract("An artifact render plan contains malformed request, artifact, or diagnostic data.");
        }

        var (exclusions, exclusionEvidence) = PrepareExclusions(request, ref diagnostics);
        var normalized = NormalizeArtifacts(artifacts);

        var header = ArtifactFileHeader.Apply(request.Profile, normalized, request.CommentSyntaxes, request.Model.Application.Id);
        normalized = header.Artifacts;
        diagnostics = [.. diagnostics, .. header.Diagnostics.Where(diagnostic => !diagnostics.Contains(diagnostic))];
        implementationGaps = header.Rebase(implementationGaps);
        requiredRemovals = header.Retain(requiredRemovals);

        var normalizedGaps = ValidateImplementationGaps(implementationGaps, normalized);
        var normalizedRefusals = ArtifactRenderRefusalDigest.Normalize(refusals);
        var refusedIds = normalizedRefusals.Select(refusal => refusal.Artifact).ToHashSet();
        if (normalized.Any(artifact => artifact.Sources.Any(refusedIds.Contains)))
        {
            throw new InvalidArtifactRenderContract("A rendered artifact cannot realize a refused semantic identity.");
        }

        var normalizedRemovals = ArtifactRemovalDigest.Validate(requiredRemovals, normalized, diagnostics);

        return new(
            request.Profile.Target,
            request.Profile.TargetVersion,
            request.Profile.Renderer,
            request.Profile.RendererVersion,
            request.Model.Application.Name,
            request.ReceivedDocument?.Revision ?? request.Model.Revision,
            normalized,
            [
                .. diagnostics
                    .OrderBy(_ => _.Severity)
                    .ThenBy(_ => _.Code, StringComparer.Ordinal)
                    .ThenBy(_ => _.Artifact.ToString(), StringComparer.Ordinal)
                    .ThenBy(_ => _.Message, StringComparer.Ordinal)
            ],
            normalizedGaps,
            normalizedRefusals,
            normalizedRemovals)
        {
            Scope = request.Scope,
            AdditionalScopes = request.AdditionalScopes,
            Exclusions = exclusions,
            ExclusionEvidence = exclusionEvidence,
            PlanEvidence = exclusionEvidence,
            InputVersions = new(
                request.ReceivedDocument?.LanguageVersion ?? request.Model.LanguageVersion,
                request.ReceivedDocument?.SemanticVersion ?? request.Model.SemanticVersion),
            InputProvenance = ArtifactRenderInputProvenance.From(request)
        };
    }

    /// <summary>
    /// Computes a deterministic output digest for a plan, including sources and typed diagnostics but not its input revision.
    /// </summary>
    /// <param name="target">The target identity.</param>
    /// <param name="targetVersion">The target version.</param>
    /// <param name="renderer">The renderer identity.</param>
    /// <param name="rendererVersion">The renderer version.</param>
    /// <param name="applicationName">The application name.</param>
    /// <param name="artifacts">The output artifacts.</param>
    /// <param name="diagnostics">The output diagnostics.</param>
    /// <returns>The lowercase SHA-256 digest.</returns>
    public static string ComputeDigest(
        string target,
        string targetVersion,
        string renderer,
        string rendererVersion,
        string applicationName,
        ImmutableArray<PlannedArtifact> artifacts,
        ImmutableArray<ArtifactRenderDiagnostic> diagnostics) =>
        ComputeDigest(target, targetVersion, renderer, rendererVersion, applicationName, artifacts, diagnostics, []);

    /// <summary>
    /// Computes the output digest, appending the implementation-gaps-v1 segment only for nonempty gaps.
    /// </summary>
    /// <param name="target">The target identity.</param>
    /// <param name="targetVersion">The target version.</param>
    /// <param name="renderer">The renderer identity.</param>
    /// <param name="rendererVersion">The renderer version.</param>
    /// <param name="applicationName">The application name.</param>
    /// <param name="artifacts">The output artifacts.</param>
    /// <param name="diagnostics">The output diagnostics.</param>
    /// <param name="implementationGaps">The output implementation gaps.</param>
    /// <returns>The lowercase SHA-256 digest.</returns>
    /// <exception cref="InvalidArtifactRenderContract">The gap metadata is malformed.</exception>
    public static string ComputeDigest(
        string target,
        string targetVersion,
        string renderer,
        string rendererVersion,
        string applicationName,
        ImmutableArray<PlannedArtifact> artifacts,
        ImmutableArray<ArtifactRenderDiagnostic> diagnostics,
        ImmutableArray<ArtifactImplementationGap> implementationGaps) =>
        ComputeDigest(target, targetVersion, renderer, rendererVersion, applicationName, artifacts, diagnostics, implementationGaps, []);

    /// <summary>
    /// Computes the output digest, adding refusals-v1 and removals-v1 only when each is nonempty.
    /// </summary>
    /// <param name="target">The target identity.</param>
    /// <param name="targetVersion">The target version.</param>
    /// <param name="renderer">The renderer identity.</param>
    /// <param name="rendererVersion">The renderer version.</param>
    /// <param name="applicationName">The application name.</param>
    /// <param name="artifacts">The output artifacts.</param>
    /// <param name="diagnostics">The output diagnostics.</param>
    /// <param name="implementationGaps">The implementation gaps.</param>
    /// <param name="refusals">The omitted-artifact refusals.</param>
    /// <param name="requiredRemovals">The required destination removals.</param>
    /// <returns>The lowercase SHA-256 digest.</returns>
    /// <exception cref="InvalidArtifactRenderContract">The metadata is malformed.</exception>
    public static string ComputeDigest(
        string target,
        string targetVersion,
        string renderer,
        string rendererVersion,
        string applicationName,
        ImmutableArray<PlannedArtifact> artifacts,
        ImmutableArray<ArtifactRenderDiagnostic> diagnostics,
        ImmutableArray<ArtifactImplementationGap> implementationGaps,
        ImmutableArray<ArtifactRenderRefusal> refusals,
        ImmutableArray<ArtifactRemoval> requiredRemovals)
    {
        // Length-prefixed fields keep arbitrary diagnostic text and artifact names unambiguous.
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, new UTF8Encoding(false), leaveOpen: true);
        foreach (var field in new[] { CurrentSchemaVersion, target, targetVersion, renderer, rendererVersion, applicationName })
        {
            writer.Write(field);
        }
        writer.Write(artifacts.Length);
        foreach (var artifact in artifacts.OrderBy(artifact => artifact.RelativePath, StringComparer.Ordinal))
        {
            writer.Write(artifact.RelativePath);
            writer.Write((int)artifact.Kind);
            writer.Write(artifact.Sha256);
            var sources = PlannedArtifact.NormalizeSources(artifact.Sources);
            writer.Write(sources.Length);
            foreach (var source in sources) writer.Write(source.ToString());
        }
        writer.Write(diagnostics.Length);
        foreach (var diagnostic in diagnostics.OrderBy(diagnostic => diagnostic.Severity)
            .ThenBy(diagnostic => diagnostic.Code, StringComparer.Ordinal)
            .ThenBy(diagnostic => diagnostic.Artifact.ToString(), StringComparer.Ordinal)
            .ThenBy(diagnostic => diagnostic.Message, StringComparer.Ordinal))
        {
            writer.Write((int)diagnostic.Severity);
            writer.Write(diagnostic.Code);
            writer.Write(diagnostic.Artifact.ToString());
            writer.Write(diagnostic.Message);
        }

        if (diagnostics.Any(diagnostic => diagnostic.Source is not null))
        {
            var located = diagnostics.Where(diagnostic => diagnostic.Source is not null)
                .OrderBy(diagnostic => diagnostic.Code, StringComparer.Ordinal)
                .ThenBy(diagnostic => diagnostic.Message, StringComparer.Ordinal)
                .ThenBy(diagnostic => diagnostic.Source!.Path, StringComparer.Ordinal)
                .ThenBy(diagnostic => diagnostic.Source!.Line)
                .ThenBy(diagnostic => diagnostic.Source!.Column)
                .ToArray();
            writer.Write(located.Length);
            foreach (var diagnostic in located)
            {
                var source = diagnostic.Source!;
                writer.Write(diagnostic.Code);
                writer.Write(diagnostic.Message);
                writer.Write(source.Path ?? string.Empty);
                writer.Write(source.Line);
                writer.Write(source.Column);
            }
        }

        ArtifactImplementationGapDigest.Write(writer, implementationGaps);
        ArtifactRenderRefusalDigest.Write(writer, refusals);
        ArtifactRemovalDigest.Write(writer, requiredRemovals);
        writer.Flush();

        return Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }

    static ImmutableArray<PlannedArtifact> NormalizeArtifacts(ImmutableArray<PlannedArtifact> artifacts)
    {
        var normalized = artifacts
            .Select(artifact => PlannedArtifact.Create(artifact.Kind, artifact.RelativePath, artifact.Bytes).WithSources(artifact.Sources).CopyFileHeaderFrom(artifact))
            .OrderBy(_ => _.RelativePath, StringComparer.Ordinal)
            .ToImmutableArray();
        if (normalized.Select(_ => _.RelativePath).Distinct(StringComparer.Ordinal).Count() != normalized.Length)
        {
            throw new InvalidArtifactRenderContract("An artifact render plan contains a duplicate relative path.");
        }

        if (normalized.Select(_ => _.RelativePath).Distinct(StringComparer.OrdinalIgnoreCase).Count() != normalized.Length)
        {
            throw new InvalidArtifactRenderContract("An artifact render plan contains paths that collide on a case-insensitive file system.");
        }
        return normalized;
    }

    static ImmutableArray<ArtifactImplementationGap> ValidateImplementationGaps(
        ImmutableArray<ArtifactImplementationGap> gaps,
        ImmutableArray<PlannedArtifact> artifacts)
    {
        var normalized = ArtifactImplementationGapDigest.Normalize(gaps);
        if (normalized.IsEmpty)
        {
            return normalized;
        }

        var byPath = artifacts.ToDictionary(artifact => artifact.RelativePath, StringComparer.Ordinal);
        foreach (var stub in normalized.SelectMany(gap => gap.Stubs)) stub.ValidateArtifact(byPath);

        return normalized;
    }

    static bool ScopeMatches(ArtifactRenderRequest request) =>
        !request.AdditionalScopes.IsDefault &&
        (request.AdditionalScopes.IsEmpty ||
            (request.Scope.Kind != ArtifactRenderScopeKind.Application && request.AdditionalScopes.All(scope => scope is not null && scope.Kind != ArtifactRenderScopeKind.Application))) &&
        new[] { request.Scope }.Concat(request.AdditionalScopes).All(scope => ScopeMatches(request, scope));

    static bool ScopeMatches(ArtifactRenderRequest request, ArtifactRenderScope scope) =>
        Enum.IsDefined(scope.Kind) &&
        scope.Kind != ArtifactRenderScopeKind.Unknown &&
        scope.Artifact.IsSet &&
        RenderScopeSelection.Exists(request, scope);
}
