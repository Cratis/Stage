// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Conformance;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;

// Screenplay gives a graph node's key property the value of the handler's key before it applies the mappings.
// A single set mapping that only repeats the key therefore adds no meaning; every other write to the key stays in the comparison.
internal static class round_trip_graph_keys
{
    public static NormalizedSemanticModel Normalize(NormalizedSemanticModel model) => model with { Root = Rewrite(model.Root) };

    static NormalizedSemanticNode Rewrite(NormalizedSemanticNode node)
    {
        if (node.Kind != NormalizedSemanticNodeKind.Object) return node;
        if (node.Members.TryGetValue("application", out var application)) return With(node, "application", Rewrite(application));
        if (!node.Members.TryGetValue("graphs", out var graphs) || !node.Members.TryGetValue("graphProjections", out var projections)) return node;

        var keys = Keys(graphs).ToHashSet();
        return With(node, "graphProjections", Each(projections, projection => RewriteProjection(projection, keys)));
    }

    static IEnumerable<(string? Graph, string? Node, string? Property)> Keys(NormalizedSemanticNode graphs) =>
        from graph in Children(graphs)
        from node in Children(graph, "nodes")
        from property in Children(node, "properties")
        where Leaf(property, "key") == "true"
        select (Leaf(graph, "name"), Leaf(node, "label"), Leaf(property, "name"));

    static NormalizedSemanticNode RewriteProjection(NormalizedSemanticNode projection, HashSet<(string? Graph, string? Node, string? Property)> keys) =>
        projection.Members.TryGetValue("nodes", out var nodes)
            ? With(projection, "nodes", Each(nodes, node => RewriteElement(node, keys, Leaf(projection, "graph"))))
            : projection;

    static NormalizedSemanticNode RewriteElement(NormalizedSemanticNode node, HashSet<(string? Graph, string? Node, string? Property)> keys, string? graph) =>
        node.Members.TryGetValue("handlers", out var handlers)
            ? With(node, "handlers", Each(handlers, handler => WithoutRepeatedKey(handler, mapping => keys.Contains((graph, Leaf(node, "name"), Leaf(mapping, "name"))))))
            : node;

    static NormalizedSemanticNode WithoutRepeatedKey(NormalizedSemanticNode handler, Func<NormalizedSemanticNode, bool> writesKey)
    {
        if (!handler.Members.TryGetValue("key", out var key) || !handler.Members.TryGetValue("mappings", out var mappings) || mappings.Kind != NormalizedSemanticNodeKind.List) return handler;

        // Two writes to the key property depend on their order, so neither is redundant on its own.
        var writes = mappings.Items.Where(writesKey).ToArray();
        if (writes is not [var write] || Leaf(write, "operation") != "\"set\"" || !write.Members.TryGetValue("source", out var source) || source.Text != key.Text) return handler;
        return With(handler, "mappings", NormalizedSemanticNode.List(mappings.Items.Where(mapping => !ReferenceEquals(mapping, write))));
    }

    static NormalizedSemanticNode With(NormalizedSemanticNode node, string name, NormalizedSemanticNode value) => NormalizedSemanticNode.Object(node.Members.SetItem(name, value));

    static NormalizedSemanticNode Each(NormalizedSemanticNode collection, Func<NormalizedSemanticNode, NormalizedSemanticNode> rewrite) => collection.Kind switch
    {
        NormalizedSemanticNodeKind.List => NormalizedSemanticNode.List(collection.Items.Select(rewrite)),
        NormalizedSemanticNodeKind.Set => NormalizedSemanticNode.Set(collection.Members.Select(member => new KeyValuePair<string, NormalizedSemanticNode>(member.Key, rewrite(member.Value)))),
        _ => collection
    };

    static IEnumerable<NormalizedSemanticNode> Children(NormalizedSemanticNode node, string name) =>
        node.Kind == NormalizedSemanticNodeKind.Object && node.Members.TryGetValue(name, out var collection) ? Children(collection) : [];

    static IEnumerable<NormalizedSemanticNode> Children(NormalizedSemanticNode collection) =>
        collection.Kind == NormalizedSemanticNodeKind.Set ? collection.Members.Values : collection.Items;

    static string? Leaf(NormalizedSemanticNode node, string name) =>
        node.Kind == NormalizedSemanticNodeKind.Object && node.Members.TryGetValue(name, out var leaf) && leaf.Kind == NormalizedSemanticNodeKind.Leaf ? leaf.Value : null;
}
