// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Specifications;

/// <summary>
/// Verifies the specifications that seed a graph, append events and assert the graph the graph projections leave behind.
/// </summary>
/// <remarks>
/// A graph specification asserts the graph, not a slice's command or read model, so it is decided by Stage's own fold of the graph
/// projections, the one the sandbox reads a graph back with: an in-memory property graph that applies the five operations of a graph
/// projection, and a specification that expects query results by the graph queries Stage evaluates over that fold. It is selected
/// with the slice that owns it, or with the application scope (or no scope at all).
/// </remarks>
static class SemanticGraphSpecifications
{
    internal const string GraphKind = "Graph";

    internal static IEnumerable<SemanticSpecificationRunRecord> Run(SemanticExecutionPlan plan, SemanticSpecificationSelection selection)
    {
        var application = plan.Model.Application;
        if (application.GraphSpecifications.IsDefaultOrEmpty) return [];

        var scopes = selection.Scopes.IsDefault ? [] : selection.Scopes;
        var slices = SemanticVersionFeatures.Slices(application).ToLookup(slice => slice.Name, StringComparer.Ordinal);
        var selected = application.Modules.SelectMany(module => SelectedSlices(module.Features, scopes, scopes.IsEmpty || scopes.Contains(application.Id) || scopes.Contains(module.Id))).ToHashSet();
        bool Selected(string owner) => slices[owner].Any(slice => selected.Contains(slice.Id));

        return application.GraphSpecifications.Where(specification => Selected(specification.Owner)).Select(specification =>
            Decide(plan.Model, specification, slices[specification.Owner].First().Id.ToString()));
    }

    static SemanticSpecificationRunRecord Decide(ExecutableSemanticModel model, SemanticGraphSpecification specification, string owner)
    {
        var application = model.Application;
        var id = $"{application.Id}/{GraphKind}/{specification.Owner}/{specification.Name}";
        if (SemanticCallerUserName.RefusesGraphFixture(application, specification))
        {
            var refusal = new SemanticUnsupportedCapability(StageExecutionCapability.Authorization, id, SemanticCallerUserName.FixtureRefusal);
            return new(id, specification.Name, owner, GraphKind, SemanticSpecificationOutcome.Unsupported, null, refusal, [], null);
        }

        var failures = SemanticGraphFold.Decide(model, specification);
        var outcome = failures.IsEmpty ? SemanticSpecificationOutcome.Passed : SemanticSpecificationOutcome.Failed;
        return new(id, specification.Name, owner, GraphKind, outcome, null, null, failures, null);
    }

    // A scope selects what it contains: the application, a module or a feature selects every slice below it, a slice selects itself.
    static IEnumerable<SemanticId> SelectedSlices(IEnumerable<SemanticFeature> features, System.Collections.Immutable.ImmutableArray<SemanticId> scopes, bool inherited)
    {
        foreach (var feature in features)
        {
            var selected = inherited || scopes.Contains(feature.Id);
            foreach (var slice in feature.Slices.Where(slice => selected || scopes.Contains(slice.Id))) yield return slice.Id;
            foreach (var id in SelectedSlices(feature.Features, scopes, selected)) yield return id;
        }
    }
}
