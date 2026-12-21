// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics.Policies;

namespace Cratis.Stage.Rendering.Cratis;

/// <summary>Classifies the errors that refuse a whole Cratis plan for safety, so the inventory never attributes them to an owner.</summary>
static class CratisSafetyRefusals
{
    // Every emitter of these codes refuses for safety: the profile, authorization and policy context, state-change destinations,
    // protected identities, body integrity, and rejected inline code, which the planner keeps plan-wide.
    static readonly FrozenSet<string> _codes = new[]
    {
        "STAGE-CRATIS-001", "STAGE-ESM-015", ConflictingPolicyBindings.Code, "STAGE-ESM-006", "STAGE-ESM-040", SemanticImplementationAdmission.BodyIntegrityCode,
        "STAGE-INLINE-INTEGRITY"
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Gets the safety classification of a request's plan diagnostics.</summary>
    /// <param name="context">The indexed request.</param>
    /// <returns>Whether a diagnostic is a safety refusal.</returns>
    /// <remarks>
    /// STAGE-ESM-016 is shared: the ESM range admission uses it for its version and audit trust refusals, and other emitters for
    /// unsupported model shapes. The range admission decides which of its diagnostics are trust refusals; the rest are owner evidence.
    /// </remarks>
    internal static Func<ArtifactRenderDiagnostic, bool> For(SemanticApplicationContext context)
    {
        var trust = CratisEsmRangeAdmission.Evaluate(context.Request, context).TrustRefusals.ToHashSet();
        return diagnostic => _codes.Contains(diagnostic.Code) || trust.Contains(diagnostic);
    }
}
