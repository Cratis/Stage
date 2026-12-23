// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Contracts;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Host;

internal static class SemanticGraphBrowser
{
    internal const string Route = "/stage/graphs";

    internal static void Map(WebApplication app, ISemanticRuntime runtime, Func<bool> ready, Func<HttpContext, IResult?>? refusal = null) =>
        app.MapGet($"{Route}/{{name}}", (HttpContext context, string name) => SemanticReadModelBrowser.OrUnread(context, () => Detail(context, name, runtime, ready, refusal)));

    static async Task<IResult> Detail(HttpContext context, string name, ISemanticRuntime runtime, Func<bool> ready, Func<HttpContext, IResult?>? refusal)
    {
        if (SemanticReadModelBrowser.Unavailable(context, runtime, ready, refusal) is { } unavailable)
        {
            return unavailable;
        }

        if (runtime is not ISemanticGraphs graphs || await graphs.Graph(name) is not { } graph)
        {
            // A fault while this request waited for the runtime gate must not read as an unknown graph.
            return SemanticReadModelBrowser.Fault(runtime) ?? Results.NotFound();
        }

        return SemanticReadModelBrowser.Fault(runtime) ?? Results.Json(
            new
            {
                graph.Name,
                nodes = graph.Nodes.Select(node => new { node.Label, node.Key, properties = Values(node.Properties) }),
                edges = graph.Edges.Select(edge => new { edge.Type, edge.Source, edge.Target, edge.Identity, properties = Values(edge.Properties) })
            },
            StageJson.Options);
    }

    static Dictionary<string, object?> Values(IEnumerable<KeyValuePair<string, Cratis.Screenplay.Semantics.SemanticValue>> properties) =>
        properties.ToDictionary(property => property.Key, property => SemanticJsonValues.ToObject(property.Value), StringComparer.Ordinal);
}
