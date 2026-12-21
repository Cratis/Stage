// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;

namespace Cratis.Stage.Contracts.Semantics;

/// <summary>
/// Loads portable Screenplay semantic execution from canonical ESM bytes.
/// </summary>
public static class SemanticEsmLoader
{
    /// <summary>
    /// Reads the ESM document, retains its wire identity and unknown members, and compiles the known projection for execution.
    /// </summary>
    /// <param name="esm">The complete canonical UTF-8 ESM document.</param>
    /// <param name="range">The inclusive range of minor versions to admit within one major.</param>
    /// <returns>The loaded model and diagnostics, or loading errors if the document or execution plan is refused.</returns>
    public static SemanticModelLoadResult Load(ReadOnlySpan<byte> esm, EsmAdmissionRange range)
    {
        UnknownPreservingSemanticDocument document;
        try
        {
            document = UnknownPreservingSemanticModelReader.Read(esm, range);
        }
        catch (InvalidSemanticContract exception)
        {
            return new(null, [new("STAGE-PLAN-033", $"The received ESM document was refused: {exception.Message}")]);
        }

        var plan = SemanticExecutionPlan.Compile(document.Model, []);
        if (!plan.Success)
        {
            return new(null, [.. plan.Issues.Select(issue => new SemanticModelLoadDiagnostic("STAGE-PLAN-004", $"{issue.Artifact}: {issue.Details}"))]);
        }

        ImmutableArray<SemanticModelLoadDiagnostic> diagnostics =
        [
            .. plan.UnselectedIssues.Select(issue => new SemanticModelLoadDiagnostic("STAGE-PLAN-004", $"{issue.Artifact}: {issue.Details}") { Severity = DiagnosticSeverity.Warning }),
            .. document.Unknowns.OrderBy(unknown => unknown.Path, StringComparer.Ordinal).ThenBy(unknown => unknown.Owner.ToString(), StringComparer.Ordinal).Select(UnknownDiagnostic)
        ];
        return new(new LoadedSemanticModel(document.Model, plan.Plan!) { ReceivedDocument = document, Diagnostics = diagnostics }, diagnostics);
    }

    static SemanticModelLoadDiagnostic UnknownDiagnostic(UnknownEsmMember unknown) => new(
        "STAGE-PLAN-034",
        $"Unknown ESM member {unknown.Name} at {unknown.Path} on {unknown.Owner}{(unknown.IsSecurityRelevant ? " (security-relevant)" : string.Empty)}.")
    {
        Severity = DiagnosticSeverity.Warning
    };
}
