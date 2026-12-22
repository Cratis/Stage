// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

internal static partial class SemanticSpecificationAdmission
{
    static IEnumerable<SemanticSpecification> WithoutUpdateOnlyHistory(
        IEnumerable<SemanticSpecification> specifications,
        SemanticApplicationContext context,
        ICollection<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var specification in specifications)
        {
            if (UpdateOnlyProjection(context, specification) is { } projection)
            {
                diagnostics.Add(RefusalDiagnostic(
                    context,
                    specification,
                    $"An event reaches an update-only handler of projection '{projection.Name}', but Chronicle's ReadModelScenario ignores update-only handlers (Cratis/Chronicle#7004)."));
                continue;
            }
            yield return specification;
        }
    }

    static SemanticProjection? UpdateOnlyProjection(SemanticApplicationContext context, SemanticSpecification specification)
    {
        var models = specification.ThenReadModels.Select(expected => expected.ReadModel)
            .Concat(specification.ThenAbsentReadModels.Select(expected => expected.ReadModel))
            .Concat(specification.ThenQueries.Where(expected => context.Queries.ContainsKey(expected.Query))
                .Select(expected => context.Queries[expected.Query].ReadModel))
            .ToHashSet();
        var projections = context.Projections.Values.Where(projection => models.Contains(projection.ReadModel) &&
            projection.Scope?.From.Any(from => from.UpdateOnly) == true).ToArray();
        if (projections.Length == 0) return null;

        var contracts = specification.GivenEvents.Select(given => given.EventContract).ToHashSet();
        if (specification.WhenAppended is { } appended) contracts.Add(appended.EventContract);
        contracts.UnionWith(UpdateOnlyCommandEvents(context, specification));
        return projections.FirstOrDefault(projection => projection.Scope!.From.Any(from => from.UpdateOnly && contracts.Contains(from.EventContract)));
    }

    static IEnumerable<SemanticId> UpdateOnlyCommandEvents(SemanticApplicationContext context, SemanticSpecification specification)
    {
        if (!specification.ThenErrors.IsEmpty || specification.ThenDenied) return [];
        return specification.When is { } action && context.Commands.TryGetValue(action.Command, out var command)
            ? SemanticProductionSelection.Taken(context.Application, command, specification).Select(produced => produced.EventContract)
            : [];
    }
}
