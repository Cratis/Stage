// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Stage.Contracts.Semantics;

namespace Cratis.Stage.Contracts.Rendering;

/// <summary>
/// Defines the semantic scope planned by a render request.
/// </summary>
public enum ArtifactRenderScopeKind
{
    /// <summary>
    /// An unknown scope. Unknown values are never admitted.
    /// </summary>
    Unknown = -1,

    /// <summary>
    /// The entire application.
    /// </summary>
    Application = 0,

    /// <summary>
    /// One module and everything below it.
    /// </summary>
    Module = 1,

    /// <summary>
    /// One feature and everything below it.
    /// </summary>
    Feature = 2,

    /// <summary>
    /// One slice.
    /// </summary>
    Slice = 3
}

/// <summary>
/// Defines a pure system that plans target artifacts without writing them.
/// </summary>
public interface IArtifactRenderPlanner
{
    /// <summary>
    /// Plans all artifacts for one immutable semantic request.
    /// </summary>
    /// <param name="request">The semantic model, execution plan, target profile, and requested scope.</param>
    /// <returns>The complete deterministic artifact plan and typed diagnostics.</returns>
    ArtifactRenderPlan Plan(ArtifactRenderRequest request);
}

/// <summary>
/// Represents one semantic planning scope.
/// </summary>
/// <param name="Kind">The scope kind.</param>
/// <param name="Artifact">The application, module, feature, or slice semantic identity.</param>
public sealed record ArtifactRenderScope(ArtifactRenderScopeKind Kind, SemanticId Artifact);

/// <summary>
/// Represents one fully resolved pure artifact-planning request.
/// </summary>
/// <param name="Model">The immutable executable semantic model.</param>
/// <param name="ExecutionPlan">The capability-admitted execution plan for <paramref name="Model"/>.</param>
/// <param name="Profile">The fully resolved target and renderer profile.</param>
/// <param name="Scope">The semantic scope to render.</param>
/// <remarks>Added attachment collections use the collection's reference equality in record comparisons.</remarks>
public sealed record ArtifactRenderRequest(
    ExecutableSemanticModel Model,
    SemanticExecutionPlan ExecutionPlan,
    ArtifactRenderProfile Profile,
    ArtifactRenderScope Scope)
{
    /// <summary>
    /// Gets the received ESM document whose bytes, revision and wire versions identify this render; null for compiled sources.
    /// </summary>
    /// <remarks>When supplied, <see cref="Model"/> must be the document's known projection; a plan for any other model is refused as malformed.</remarks>
    public UnknownPreservingSemanticDocument? ReceivedDocument { get; init; }

    /// <summary>
    /// Gets the originating source compilation as provenance for a model produced in process rather than received as ESM.
    /// </summary>
    public SemanticCompilation? SourceCompilation { get; init; }

    /// <summary>
    /// Gets additional scopes whose slices are unioned with <see cref="Scope"/>. Application scope cannot be combined with others.
    /// </summary>
    public ImmutableArray<ArtifactRenderScope> AdditionalScopes { get; init; } = [];

    /// <summary>Gets actual typed semantic address assignments from the source compilation. Empty means unavailable, never inferred.</summary>
    public ImmutableArray<SemanticIdentityAssignment> SemanticIdentities { get; init; } = [];

    /// <summary>Gets the authored lifecycle example positions; empty for direct semantic model inputs.</summary>
    public ImmutableDictionary<LifecycleExampleIdentity, SourceLocation> LifecycleExampleOrigins { get; init; } = [];

    /// <summary>
    /// Gets compiler exclusions removed before this request's executable model was built. Excluded units have no leaf identity
    /// and are not inventory owners. Stage retains all supplied entries as parent-owned plan evidence and does not discover
    /// exclusions itself. Empty preserves existing behavior; default or malformed metadata is rejected.
    /// </summary>
    public ImmutableArray<SemanticExclusion> Exclusions { get; init; } = [];

    /// <summary>Gets the original compiler catalog when available; null leaves direct ESM inventory unavailable.</summary>
    public SemanticIdentityCatalog? IdentityCatalog { get; init; }

    /// <summary>
    /// Gets the language comment syntaxes used by Stage to apply the final file header.
    /// </summary>
    public ArtifactCommentSyntaxes CommentSyntaxes { get; init; } = ArtifactCommentSyntaxes.Default;

    /// <summary>Compiler requirements for the model; the planner verifies their content revisions before using a body.</summary>
    public ImmutableArray<SemanticImplementationRequirement> ImplementationRequirements { get; init; } = [];

    /// <summary>The sidecar contract revision declared by the producer. Unknown revisions are refused.</summary>
    public uint TypedContextContractRevision { get; init; } = 1;

    /// <summary>Typed contexts from the compilation that produced <see cref="Model"/> and <see cref="ImplementationRequirements"/>.</summary>
    public ImmutableArray<SemanticTypedContextDescriptor> TypedContextDescriptors { get; init; } = [];

    /// <summary>Resolved implementation bodies keyed by stable requirement identity, not by file path.</summary>
    public ImmutableDictionary<string, string> ImplementationContents { get; init; } = [];

    /// <summary>Attachment-loader diagnostics to include with a missing body's render diagnostic.</summary>
    public ImmutableArray<Diagnostic> AttachmentDiagnostics { get; init; } = [];

    /// <summary>
    /// Gets the optional whole-application baseline assessment. Not supplied preserves unchecked rendering.
    /// </summary>
    public ReleaseBaselineAssessment ReleaseBaseline { get; init; } = ReleaseBaselineAssessment.NotSupplied;

    /// <summary>
    /// Gets whether the received document, if any, is the document <see cref="Model"/> was projected from.
    /// </summary>
    /// <returns>True when there is no received document or its projection has the model's revision.</returns>
    internal bool ReceivedDocumentMatchesModel() => ReceivedDocument is null || ReceivedDocument.Model.Revision == Model.Revision;
}
