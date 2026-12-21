// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Stage.Contracts.Rendering;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

internal sealed record CratisEsmRangeVerdict(
    EsmSupportStanding Standing,
    ImmutableArray<ArtifactRenderDiagnostic> Diagnostics,
    ImmutableArray<ArtifactRenderDegradation> Evidence)
{
    internal bool IsAdmitted => Standing.Version is EsmVersionStanding.Audited or EsmVersionStanding.NewerWithinRange &&
        !Diagnostics.Any(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);

    // The range admission uses STAGE-ESM-016 only to refuse an unadmitted ESM pair or an unaudited security-relevant member.
    internal IEnumerable<ArtifactRenderDiagnostic> TrustRefusals => Diagnostics.Where(diagnostic =>
        diagnostic.Code == CratisEsmRangeAdmission.TrustRefusalCode && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);
}
