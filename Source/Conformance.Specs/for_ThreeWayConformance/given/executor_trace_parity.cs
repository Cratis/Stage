// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;

namespace Cratis.Stage.Conformance.Specs.for_ThreeWayConformance.given;

internal static class executor_trace_parity
{
    public static IReadOnlyList<string> Compare(SemanticSpecificationRunRecord stage, SemanticSpecificationRun reference, out bool skipped)
    {
        if (stage.Outcome == SemanticSpecificationOutcome.Unsupported || stage.Trace is not { } trace || reference.Execution is SemanticUnsupported)
        {
            skipped = true;
            return [];
        }

        skipped = false;
        var differences = new List<string>();
        if (reference.Passed != (stage.Outcome == SemanticSpecificationOutcome.Passed))
        {
            differences.Add($"Verdict: reference Passed={reference.Passed}, Stage Outcome={stage.Outcome}");
        }

        var referenceKind = reference.Execution.Kind.ToString();
        if (stage.ExecutionKind != referenceKind)
        {
            differences.Add($"ExecutionKind: reference {referenceKind}, Stage {stage.ExecutionKind ?? "<null>"}");
        }

        switch (reference.Execution)
        {
            case SemanticAccepted accepted:
                CompareOrdered("Facts.EventContract", [.. accepted.Facts.Select(fact => fact.EventContract.ToString())], [.. trace.Facts.Select(fact => fact.EventContract)], differences);
                CompareOrdered("Facts.Route", [.. accepted.Facts.Select(fact => fact.Route)], [.. trace.Facts.Select(fact => fact.Route)], differences);
                break;
            case SemanticRejected rejected when trace.Rejection != rejected.Details:
                differences.Add($"Rejection: reference {rejected.Details}, Stage {trace.Rejection ?? "<null>"}");
                break;
        }

        return differences;
    }

    static void CompareOrdered<T>(string field, IReadOnlyList<T> reference, IReadOnlyList<T> stage, List<string> differences)
    {
        var commonLength = Math.Min(reference.Count, stage.Count);
        for (var index = 0; index < commonLength; index++)
        {
            if (!EqualityComparer<T>.Default.Equals(reference[index], stage[index]))
            {
                differences.Add($"{field}[{index}]: reference {reference[index]?.ToString() ?? "<null>"}, Stage {stage[index]?.ToString() ?? "<null>"}");
                return;
            }
        }

        if (reference.Count != stage.Count)
        {
            differences.Add($"{field}[{commonLength}]: reference has {reference.Count} entries, Stage has {stage.Count}");
        }
    }
}
