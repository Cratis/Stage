// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using Cratis.Arc.Neo4j;
using Cratis.Arc.Queries;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Api;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Supplies compatibility and keyed query performers for a semantic runtime.
/// </summary>
public sealed class SemanticRuntimeQueryPerformerProvider : IQueryPerformerProvider
{
    readonly List<IQueryPerformer> _performers = [];

    /// <summary>
    /// Creates the performers when the opt-in runtime is present.
    /// </summary>
    /// <param name="runtimes">The optional semantic runtime.</param>
    /// <param name="factories">The optional type factory.</param>
    /// <param name="contexts">The optional HTTP accessor.</param>
    public SemanticRuntimeQueryPerformerProvider(
        IEnumerable<ISemanticRuntime> runtimes,
        IEnumerable<DynamicTypeFactory> factories,
        IEnumerable<IHttpContextAccessor> contexts)
        : this(runtimes, factories, contexts, null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SemanticRuntimeQueryPerformerProvider"/> class that also serves queries that read a graph.
    /// </summary>
    /// <param name="runtimes">The optional semantic runtime.</param>
    /// <param name="factories">The optional type factory.</param>
    /// <param name="contexts">The optional HTTP accessor.</param>
    /// <param name="services">
    /// The service provider the graph session factory is taken from, and only for a model that declares a graph query. Taking the factory as a
    /// constructor dependency would make every host resolve it, and the factory cannot be built unless Neo4j is configured.
    /// </param>
    [ActivatorUtilitiesConstructor]
    public SemanticRuntimeQueryPerformerProvider(
        IEnumerable<ISemanticRuntime> runtimes,
        IEnumerable<DynamicTypeFactory> factories,
        IEnumerable<IHttpContextAccessor> contexts,
        IServiceProvider? services)
    {
        var runtime = runtimes.FirstOrDefault();
        var factory = factories.FirstOrDefault();
        var context = contexts.FirstOrDefault();
        if (runtime is null || factory is null || context is null)
        {
            return;
        }

        foreach (var located in SemanticModelWalker.Slices(runtime.Plan.Model))
        {
            foreach (var readModel in located.Slice.ReadModels)
            {
                var name = ModelNaming.ToIdentifier(readModel.Name);
                var type = factory.CreateReadModelType(located.TypeNamespace, name);
                var targets = runtime.Plan.Queries.Values.Where(query => query.ReadModel == readModel.Id).ToArray();
                if (targets.Length > 0 && targets.All(query => query.Authorization is null && query.Argument?.Source is null))
                {
                    // A modeled query that shares a conventional name is served as itself below; registering the
                    // conventional one too would give two performers one identity.
                    var modeledNames = located.Slice.Queries.Select(query => ModelNaming.ToIdentifier(query.Name)).ToHashSet(StringComparer.Ordinal);
                    var byIdName = $"Get{name}ById";
                    var allName = $"All{ModelNaming.Pluralize(name)}";

                    // A read model with several key parts has no single id, so it gets no conventional by-id lookup.
                    if (!modeledNames.Contains(byIdName) && !SemanticQueryKeys.IsComposite(readModel))
                    {
                        _performers.Add(new SemanticRuntimeQueryPerformer(type, byIdName, located.CanonicalLocation, runtime, readModel, null, context, true));
                    }

                    if (!modeledNames.Contains(allName))
                    {
                        var filters = targets.Select(query => query.Argument?.Name).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                        _performers.Add(new SemanticRuntimeQueryPerformer(type, allName, located.CanonicalLocation, runtime, readModel, null, context, false, filters));
                    }
                }
            }

            var sessions = GraphSessions(services, runtime);
            var graphs = runtime as ISemanticGraphs;
            if (sessions is not null || graphs is not null)
            {
                foreach (var graphQuery in runtime.Plan.Model.Application.GraphQueries.Where(candidate => located.Slice.Queries.All(query => query.Name != candidate.Name) && OwnedBy(located, candidate)))
                {
                    var model = runtime.Plan.ReadModels[graphQuery.ReadModel];
                    var graph = runtime.Plan.Model.Application.Graphs.Single(candidate => candidate.Name == graphQuery.Graph);
                    var type = factory.CreateReadModelType(located.TypeNamespace, ModelNaming.ToIdentifier(model.Name));
                    _performers.Add(new SemanticGraphQueryPerformer(type, ModelNaming.ToIdentifier(graphQuery.Name), located.CanonicalLocation, runtime, graphQuery, graph, model, sessions, graphs, context));
                }
            }

            foreach (var query in located.Slice.Queries)
            {
                var model = runtime.Plan.ReadModels[query.ReadModel];
                var name = ModelNaming.ToIdentifier(model.Name);
                var type = factory.CreateReadModelType(located.TypeNamespace, name);
                _performers.Add(new SemanticRuntimeQueryPerformer(type, ModelNaming.ToIdentifier(query.Name), located.CanonicalLocation, runtime, model, query, context, query.Argument is not null));
            }
        }
    }

    /// <inheritdoc/>
    public IEnumerable<IQueryPerformer> Performers => _performers;

    /// <inheritdoc/>
    public bool TryGetPerformerFor(FullyQualifiedQueryName query, [NotNullWhen(true)] out IQueryPerformer? performer)
    {
        performer = _performers.Find(candidate => candidate.FullyQualifiedName == query);
        return performer is not null;
    }

    // The model does not record which slice declares a graph query; it lives in the one that declares the read model it returns.
    static bool OwnedBy(LocatedSemanticSlice located, SemanticGraphQuery query) =>
        located.Slice.ReadModels.Any(readModel => readModel.Id == query.ReadModel);

    // A model without a graph query never asks for the factory, so a host without Neo4j never builds one. A model that has one but no
    // configured Neo4j is served from the runtime's own fold of the committed facts instead.
    static IGraphSessionFactory? GraphSessions(IServiceProvider? services, ISemanticRuntime runtime)
    {
        if (services is null || runtime.Plan.Model.Application.GraphQueries.IsDefaultOrEmpty)
        {
            return null;
        }

        try
        {
            return services.GetService<IGraphSessionFactory>();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
