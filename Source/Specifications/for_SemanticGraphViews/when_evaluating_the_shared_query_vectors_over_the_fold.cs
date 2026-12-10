// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Specifications.for_SemanticGraphViews;

/// <summary>
/// Evaluates every case of the shared graph view query vectors with Stage's own graph queries over its fold, and holds the rows to the
/// exact expected result, which is also what Screenplay's reference runner and Chronicle's reference executor return.
/// </summary>
public class when_evaluating_the_shared_query_vectors_over_the_fold : given.the_shared_graph_views
{
    static readonly Dictionary<string, (string Query, string[] Arguments)> _queries = new(StringComparer.Ordinal)
    {
        ["PersonWithGroups|list|"] = ("PeopleWithGroups", []),
        ["PersonWithGroups|list|related:groups(property:id)"] = ("PeopleInGroup", ["groupId"]),
        ["PersonWithGroups|list|property:name"] = ("PeopleNamed", ["name"]),
        ["PersonWithGroups|single|property:id"] = ("PersonById", ["personId"]),
        ["PersonWithGroups|single|property:name"] = ("PersonNamed", ["name"]),
        ["GroupWithMembers|list|"] = ("GroupsWithMembers", []),
        ["GroupWithMembers|list|related:members(property:name)"] = ("GroupsWithMemberNamed", ["name"]),
        ["GroupWithParent|list|"] = ("GroupsWithParent", []),
        ["PersonRoles|list|"] = ("PeopleWithRoles", [])
    };

    readonly List<string> _mismatches = [];
    int _cases;

    void Because()
    {
        var vectors = Fixture("graph-views-query-vectors.json");
        var state = Seeded(vectors);
        var names = _application.Types.SelectMany(type => type.Properties).ToDictionary(property => property.Id, property => property.Name);
        foreach (var vector in vectors["cases"]!.AsArray())
        {
            _cases++;
            var clauses = vector!["clauses"]!.AsArray();
            var key = $"{vector["view"]}|{vector["shape"]}|{string.Join(" and ", clauses.Select(Signature))}";
            if (!_queries.TryGetValue(key, out var mapped))
            {
                _mismatches.Add($"{vector["name"]}: no query expresses '{key}'");
                continue;
            }

            var query = _application.GraphQueries.Single(candidate => candidate.Name == mapped.Query);
            var arguments = mapped.Arguments.Zip(clauses.SelectMany(Values)).ToDictionary(pair => pair.First, pair => (string?)pair.Second, StringComparer.Ordinal);
            var rows = SemanticGraphQueries.Rows(_application, state, query, arguments).Select(row => Json(row, names)).ToList();
            JsonNode? actual = vector["shape"]!.GetValue<string>() == "single" ? rows.FirstOrDefault() : new JsonArray([.. rows]);
            if (!JsonNode.DeepEquals(actual, vector["expected"]))
            {
                _mismatches.Add($"{vector["name"]}: expected {vector["expected"]?.ToJsonString() ?? "null"}, but the fold returned {actual?.ToJsonString() ?? "null"}");
            }
        }
    }

    [Fact] void should_evaluate_every_vector() => _cases.ShouldEqual(9);
    [Fact] void should_return_exactly_the_expected_results() => _mismatches.ShouldBeEmpty();

    static string Signature(JsonNode? clause) => clause!["kind"]!.GetValue<string>() == "related"
        ? $"related:{clause["member"]}({string.Join(" and ", clause["clauses"]!.AsArray().Select(Signature))})"
        : $"property:{clause["member"]}";

    static IEnumerable<string> Values(JsonNode? clause) => clause!["kind"]!.GetValue<string>() == "related"
        ? clause["clauses"]!.AsArray().SelectMany(Values)
        : [clause["value"]!.GetValue<string>()];

    static ImmutableArray<SemanticGraphPropertyValue> Properties(JsonNode? properties) =>
        [.. properties!.AsObject().Select(property => new SemanticGraphPropertyValue(property.Key, SemanticValue.Text(property.Value!.GetValue<string>())))];

    SemanticGraphState Seeded(JsonNode vectors)
    {
        var graph = vectors["graph"]!.GetValue<string>();
        var state = new SemanticGraphState(_application);
        var nodes = vectors["nodes"]!.AsArray().Select(node => new SemanticGraphElementStep(true, false, node!["label"]!.GetValue<string>(), SemanticValue.Text(node["key"]!.GetValue<string>()), Properties(node["properties"])));
        var edges = vectors["edges"]!.AsArray().Select(edge => new SemanticGraphElementStep(false, false, edge!["type"]!.GetValue<string>(), SemanticValue.Text(edge["source"]!["key"]!.GetValue<string>()), Properties(edge["properties"]))
        {
            Target = SemanticValue.Text(edge["target"]!["key"]!.GetValue<string>()),
            Identity = edge["identity"] is { } identity ? SemanticValue.Text(identity.GetValue<string>()) : null
        });
        state.Seed(new SemanticGraphStep(graph, [.. nodes, .. edges]));
        return state;
    }

    static JsonObject Json(Dictionary<string, SemanticValue> row, Dictionary<SemanticId, string> names) =>
        new(row.Select(entry => KeyValuePair.Create(entry.Key, Json(entry.Value, names))));

    static JsonNode? Json(SemanticValue value, Dictionary<SemanticId, string> names) => value switch
    {
        SemanticNullValue => null,
        SemanticTextValue text => JsonValue.Create(text.Value),
        SemanticArrayValue list => new JsonArray([.. list.Values.Select(item => Json(item, names))]),
        SemanticCompositeValue composite => new JsonObject(composite.Properties.Select(member => KeyValuePair.Create(names[member.TargetProperty], Json(member.Value, names)))),
        _ => JsonValue.Create(value.ToString())
    };
}
