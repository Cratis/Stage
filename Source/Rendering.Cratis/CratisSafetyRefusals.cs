// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Frozen;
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

    /// <summary>Gets the safety classification of a request's plan diagnostics.</summary>
    /// <param name="context">The indexed request.</param>
    /// <returns>Whether a diagnostic is a safety refusal.</returns>
    /// <remarks>
    /// Some codes are shared, so the emitting admission decides. STAGE-ESM-016 is a safety refusal only for the ESM range admission's
    /// version and audit trust refusals; its other emitters refuse unsupported model shapes. STAGE-ESM-015 and STAGE-ESM-006 are safety
    /// refusals except for the shape refusals their admissions name: a handler's composite snapshot, and productions refused for an
    /// arithmetic condition, duplicate tags or an event type while their destination and mappings render.
    /// </remarks>
    internal static Func<ArtifactRenderDiagnostic, bool> For(SemanticApplicationContext context)
    {
        var trust = CratisEsmRangeAdmission.Evaluate(context.Request, context).TrustRefusals.Select(Key).ToHashSet();
        var shapes = context.SelectedSlices().SelectMany(located => located.Slice.Commands).SelectMany(command => ShapeRefusals(context, command)).Select(Key).ToHashSet();
        return diagnostic => trust.Contains(Key(diagnostic)) || (_codes.Contains(diagnostic.Code) && !shapes.Contains(Key(diagnostic)));
    }

    static IEnumerable<ArtifactRenderDiagnostic> ShapeRefusals(SemanticApplicationContext context, SemanticCommand command)
    {
        foreach (var refusal in SemanticCratisAdmission.ProductionShapeRefusals(context, command)) yield return refusal;
        if (SemanticCommandBodyAdmission.CompositeSnapshotRefusal(command, context) is { } composite) yield return composite;
    }

    static (string Code, string Message, SemanticId Artifact) Key(ArtifactRenderDiagnostic diagnostic) => (diagnostic.Code, diagnostic.Message, diagnostic.Artifact);
}
