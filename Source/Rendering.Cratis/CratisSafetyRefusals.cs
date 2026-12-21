// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics.Policies;

namespace Cratis.Stage.Rendering.Cratis;

/// <summary>Classifies the errors that refuse a whole Cratis plan for safety, so the inventory never attributes them to an owner.</summary>
static class CratisSafetyRefusals
{
    // These codes refuse for safety: the profile, authorization and policy context, event routing, protected identities, body
    // integrity, and rejected inline code, which the planner keeps plan-wide. Shared codes are narrowed by their emitters below.
    static readonly FrozenSet<string> _codes = new[]
    {
        "STAGE-CRATIS-001", "STAGE-ESM-015", ConflictingPolicyBindings.Code, "STAGE-ESM-006", "STAGE-ESM-040", SemanticImplementationAdmission.BodyIntegrityCode,
        "STAGE-INLINE-INTEGRITY"
    }.ToFrozenSet(StringComparer.Ordinal);

    static readonly FrozenSet<string> _sharedCodes = new[] { "STAGE-ESM-015", "STAGE-ESM-006" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Gets the safety classification of a refused plan's errors.</summary>
    /// <param name="context">The indexed request.</param>
    /// <param name="errors">The plan's original errors.</param>
    /// <returns>Whether an error is a safety refusal.</returns>
    /// <remarks>
    /// Some codes are shared, so the emitting admission decides. STAGE-ESM-016 is a safety refusal only for the ESM range admission's
    /// version and audit trust refusals; its other emitters refuse unsupported model shapes. STAGE-ESM-015 and STAGE-ESM-006 are safety
    /// refusals except for the shape refusals their admissions name: a handler's composite snapshot, and productions refused for an
    /// arithmetic condition, duplicate tags or an event type while their destination and mappings render. The admissions are replayed
    /// only for the errors that need them; when a replay cannot complete, the error stays a safety refusal.
    /// </remarks>
    internal static Func<ArtifactRenderDiagnostic, bool> For(SemanticApplicationContext context, IReadOnlyCollection<ArtifactRenderDiagnostic> errors)
    {
        HashSet<(string Code, string Message, SemanticId Artifact)>? trust = errors.Any(error => error.Code == CratisEsmRangeAdmission.TrustRefusalCode) ? TrustRefusals(context) : [];
        var shapes = errors
            .Where(error => _sharedCodes.Contains(error.Code) && context.Commands.ContainsKey(error.Artifact))
            .Select(error => error.Artifact)
            .Distinct()
            .SelectMany(command => ShapeRefusals(context, context.Commands[command]))
            .Select(Key)
            .ToHashSet();
        return diagnostic => (trust is null && diagnostic.Code == CratisEsmRangeAdmission.TrustRefusalCode) || trust?.Contains(Key(diagnostic)) == true ||
            (_codes.Contains(diagnostic.Code) && !shapes.Contains(Key(diagnostic)));
    }

    // Null when the range admission cannot be replayed, so every STAGE-ESM-016 error stays a safety refusal.
    static HashSet<(string Code, string Message, SemanticId Artifact)>? TrustRefusals(SemanticApplicationContext context)
    {
        try
        {
            return [.. CratisEsmRangeAdmission.Evaluate(context.Request, context).TrustRefusals.Select(Key)];
        }
        catch (Exception exception) when (IsReplayFailure(exception))
        {
            return null;
        }
    }

    static ImmutableArray<ArtifactRenderDiagnostic> ShapeRefusals(SemanticApplicationContext context, SemanticCommand command)
    {
        try
        {
            ImmutableArray<ArtifactRenderDiagnostic> refusals = [.. SemanticCratisAdmission.ProductionShapeRefusals(context, command)];
            return SemanticCommandBodyAdmission.CompositeSnapshotRefusal(command, context) is { } composite ? refusals.Add(composite) : refusals;
        }
        catch (Exception exception) when (IsReplayFailure(exception))
        {
            return [];
        }
    }

    // Admission refuses a model it cannot index before it reaches these checks; a replay of such a model must not fail enrichment.
    static bool IsReplayFailure(Exception exception) => exception is not OutOfMemoryException;

    static (string Code, string Message, SemanticId Artifact) Key(ArtifactRenderDiagnostic diagnostic) => (diagnostic.Code, diagnostic.Message, diagnostic.Artifact);
}
