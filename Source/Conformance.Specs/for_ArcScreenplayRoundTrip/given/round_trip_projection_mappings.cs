// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Screenplay.Conformance;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;

// Flat transition assignments commute when neither side writes the same resolved target twice.
internal static class round_trip_projection_mappings
{
    const string FlatMappings = "/projections/transitions/mappings";

    public static SemanticModelComparison Compare(NormalizedSemanticModel expected, NormalizedSemanticModel actual)
    {
        var (expectedRoot, actualRoot) = Match(expected.Root, actual.Root, string.Empty);
        return SemanticModelEquivalence.Compare(expected with { Root = expectedRoot }, actual with { Root = actualRoot });
    }

    static (NormalizedSemanticNode Expected, NormalizedSemanticNode Actual) Match(NormalizedSemanticNode expected, NormalizedSemanticNode actual, string path)
    {
        if (expected.Kind != actual.Kind) return (expected, actual);
        if (expected.Kind == NormalizedSemanticNodeKind.List)
        {
            return path.EndsWith(FlatMappings, StringComparison.Ordinal) && ByTarget(expected) is { } expectedAssignments && ByTarget(actual) is { } actualAssignments
                ? (expectedAssignments, actualAssignments)
                : MatchItems(expected, actual, path);
        }

        return expected.Kind == NormalizedSemanticNodeKind.Leaf ? (expected, actual) : MatchMembers(expected, actual, path);
    }

    static (NormalizedSemanticNode, NormalizedSemanticNode) MatchItems(NormalizedSemanticNode expected, NormalizedSemanticNode actual, string path)
    {
        var left = expected.Items.ToBuilder();
        var right = actual.Items.ToBuilder();
        for (var index = 0; index < Math.Min(left.Count, right.Count); index++)
        {
            (left[index], right[index]) = Match(left[index], right[index], path);
        }

        return (NormalizedSemanticNode.List(left), NormalizedSemanticNode.List(right));
    }

    static (NormalizedSemanticNode, NormalizedSemanticNode) MatchMembers(NormalizedSemanticNode expected, NormalizedSemanticNode actual, string path)
    {
        var left = expected.Members.ToBuilder();
        var right = actual.Members.ToBuilder();
        var isObject = expected.Kind == NormalizedSemanticNodeKind.Object;
        foreach (var (name, value) in expected.Members)
        {
            if (right.TryGetValue(name, out var other))
            {
                (left[name], right[name]) = Match(value, other, isObject ? $"{path}/{name}" : path);
            }
        }

        return isObject ? (NormalizedSemanticNode.Object(left), NormalizedSemanticNode.Object(right)) : (NormalizedSemanticNode.Set(left), NormalizedSemanticNode.Set(right));
    }

    static NormalizedSemanticNode? ByTarget(NormalizedSemanticNode list)
    {
        var assignments = new Dictionary<string, NormalizedSemanticNode>(StringComparer.Ordinal);
        foreach (var assignment in list.Items)
        {
            if (Target(assignment) is not { } target || !assignments.TryAdd(target, assignment))
            {
                return null;
            }
        }

        return NormalizedSemanticNode.Set(assignments);
    }

    static string? Target(NormalizedSemanticNode mapping)
    {
        if (mapping.Kind != NormalizedSemanticNodeKind.Object ||
            !mapping.Members.TryGetValue("targetProperty", out var target) ||
            target.Kind != NormalizedSemanticNodeKind.Leaf ||
            !target.Value.StartsWith('"'))
        {
            return null;
        }

        var reference = JsonSerializer.Deserialize<string>(target.Value);
        return reference?.StartsWith("@/application/", StringComparison.Ordinal) == true ? reference[1..] : null;
    }
}
