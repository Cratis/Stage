// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Screenplay.Conformance;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;

// Screenplay gives a root document's identifier the value of its key and refuses a projection where the two disagree.
// A set mapping that only repeats the key therefore adds no meaning; every other identifier mapping stays in the comparison.
internal static class round_trip_projection_identifiers
{
    const string ReadModelProperties = "/readModels/properties";
    const string RootTransitions = "/projections/scope/from";

    public static NormalizedSemanticModel Normalize(NormalizedSemanticModel model)
    {
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        CollectIdentifiers(model.Root, string.Empty, identifiers);
        return model with { Root = Rewrite(model.Root, string.Empty, identifiers) };
    }

    static void CollectIdentifiers(NormalizedSemanticNode node, string path, HashSet<string> identifiers)
    {
        if (node.Kind == NormalizedSemanticNodeKind.Object &&
            path.EndsWith(ReadModelProperties, StringComparison.Ordinal) &&
            Leaf(node, "identifier") == "true" &&
            Leaf(node, "id") is { } id)
        {
            identifiers.Add(JsonSerializer.Serialize($"@{JsonSerializer.Deserialize<string>(id)}"));
        }

        if (node.Kind == NormalizedSemanticNodeKind.List)
        {
            foreach (var item in node.Items) CollectIdentifiers(item, path, identifiers);
        }
        else if (node.Kind != NormalizedSemanticNodeKind.Leaf)
        {
            foreach (var (name, value) in node.Members) CollectIdentifiers(value, MemberPath(node, path, name), identifiers);
        }
    }

    static NormalizedSemanticNode Rewrite(NormalizedSemanticNode node, string path, HashSet<string> identifiers) => node.Kind switch
    {
        NormalizedSemanticNodeKind.Leaf => node,
        NormalizedSemanticNodeKind.List => NormalizedSemanticNode.List(node.Items.Select(item => Rewrite(item, path, identifiers))),
        NormalizedSemanticNodeKind.Set => NormalizedSemanticNode.Set(RewriteMembers(node, path, identifiers)),
        _ when path.EndsWith(RootTransitions, StringComparison.Ordinal) => WithoutRepeatedKey(node, identifiers),
        _ => NormalizedSemanticNode.Object(RewriteMembers(node, path, identifiers))
    };

    static IEnumerable<KeyValuePair<string, NormalizedSemanticNode>> RewriteMembers(NormalizedSemanticNode node, string path, HashSet<string> identifiers) =>
        node.Members.Select(member => new KeyValuePair<string, NormalizedSemanticNode>(member.Key, Rewrite(member.Value, MemberPath(node, path, member.Key), identifiers)));

    static NormalizedSemanticNode WithoutRepeatedKey(NormalizedSemanticNode transition, HashSet<string> identifiers)
    {
        if (!transition.Members.TryGetValue("mappings", out var mappings) || mappings.Kind != NormalizedSemanticNodeKind.List ||
            !transition.Members.TryGetValue("key", out var key) || key.Kind != NormalizedSemanticNodeKind.Object ||
            !key.Members.TryGetValue("value", out var value))
        {
            return transition;
        }

        // Two writes to the identifier depend on their order, so neither is redundant on its own.
        var writes = mappings.Items.Where(mapping => Target(mapping) is { } target && identifiers.Contains(target)).ToArray();
        if (writes is not [var write] || Leaf(write, "operation") != "\"set\"" || !write.Members.TryGetValue("source", out var source) || source.Text != value.Text)
        {
            return transition;
        }

        var remaining = NormalizedSemanticNode.List(mappings.Items.Where(mapping => !ReferenceEquals(mapping, write)));
        return NormalizedSemanticNode.Object(transition.Members.SetItem("mappings", remaining));
    }

    static string? Target(NormalizedSemanticNode mapping) =>
        mapping.Kind == NormalizedSemanticNodeKind.Object &&
        mapping.Members.TryGetValue("target", out var target) &&
        target.Kind == NormalizedSemanticNodeKind.List &&
        target.Items is [var single] &&
        single.Kind == NormalizedSemanticNodeKind.Leaf
            ? single.Value
            : null;

    static string? Leaf(NormalizedSemanticNode node, string name) =>
        node.Members.TryGetValue(name, out var leaf) && leaf.Kind == NormalizedSemanticNodeKind.Leaf ? leaf.Value : null;

    static string MemberPath(NormalizedSemanticNode node, string path, string name) =>
        node.Kind == NormalizedSemanticNodeKind.Object ? $"{path}/{name}" : path;
}
