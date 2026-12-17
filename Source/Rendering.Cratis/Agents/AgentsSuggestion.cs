// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Agents;

/// <summary>
/// Builds the opt-in suggestion of a starting agents allowlist that lists only read-only queries.
/// </summary>
internal static class AgentsSuggestion
{
    /// <summary>
    /// The code for a suggested starting agents allowlist.
    /// </summary>
    /// <remarks>This code is permanent and must not be reused for another diagnostic.</remarks>
    internal const string Code = "STAGE-AGENTS-001";

    // Match Screenplay's recommended maximum (PLAY1167).
    const int MaximumQueries = 20;

    internal static ImmutableArray<CratisPlanDiagnostic> AppendIfRequested(
        ImmutableArray<CratisPlanDiagnostic> diagnostics, bool requested, ArtifactRenderPlan plan, SemanticApplication application)
    {
        if (!requested || plan.Outcome == ArtifactRenderOutcome.Refused) return diagnostics;
        return For(application) is { } suggestion ? diagnostics.Add(suggestion) : diagnostics;
    }

    internal static CratisPlanDiagnostic? For(SemanticApplication application)
    {
        if (application.Agents is not null) return null;

        var queries = application.Modules
            .SelectMany(module => module.Features.SelectMany(feature => QueriesIn(feature, module.Name, application)))
            .ToLookup(query => query.Name, StringComparer.Ordinal);
        var targets = queries.SelectMany(group => group)
            .Where(query => query.Suggestible)
            .OrderBy(query => query.QualifiedName, StringComparer.Ordinal)
            .DistinctBy(query => query.QualifiedName, StringComparer.Ordinal)
            .ToArray();
        if (targets.Length == 0) return null;

        var leftOut = targets.Length > MaximumQueries
            ? $" {targets.Length - MaximumQueries} more queries were left out; add only those agents need."
            : string.Empty;
        var lines = new List<string>
        {
            $"Suggested starting agents block (read-only queries only, no commands). Nothing is exposed until you add it to the model and review each entry; operations without authorize remain callable by any token holder.{leftOut}",
            "agents",
            "  tokens personal"
        };
        foreach (var target in targets.Take(MaximumQueries))
        {
            var reference = queries[target.Name].Count() == 1 ? target.Name : target.QualifiedName;
            lines.Add($"  query {reference}");
            lines.Add("    scope read");
            lines.Add($"    description \"Read {Identifiers.ToWords(target.Name)}.\"");
        }

        return new(Code, ArtifactRenderDiagnosticSeverity.Information, string.Join('\n', lines), application.Id, null);
    }

    static IEnumerable<QueryTarget> QueriesIn(SemanticFeature feature, string parent, SemanticApplication application)
    {
        var path = $"{parent}.{feature.Name}";
        foreach (var slice in feature.Slices)
        {
            var slicePath = $"{path}.{slice.Name}";
            foreach (var query in slice.Queries)
            {
                yield return new(query.Name, $"{slicePath}.{query.Name}", Suggestible: true);
            }

            // The model does not retain whether performed queries are global, but their names still affect resolution.
            foreach (var query in slice.PerformedQueries)
            {
                yield return new(query.Name, $"{slicePath}.{query.Name}", Suggestible: false);
            }

            foreach (var query in application.GraphQueries.Where(query => query.Id is not null && query.DeclaringSlice == slice.Id))
            {
                yield return new(query.Name, $"{slicePath}.{query.Name}", Suggestible: true);
            }
        }

        foreach (var query in feature.Features.SelectMany(nested => QueriesIn(nested, path, application)))
        {
            yield return query;
        }
    }

    sealed record QueryTarget(string Name, string QualifiedName, bool Suggestible);
}
