// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Screenplay.Conformance;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip;

public class when_comparing_graph_keys : Specification
{
    [Theory]
    [InlineData("eventSourceIdentity")]
    [InlineData("eventProperty")]
    void should_treat_a_mapping_that_repeats_the_key_as_equivalent(string key)
    {
        var name = Mapping("name", "literal");

        Compare(Model(key, name, Mapping("personId", key)), Model(key, name)).IsEquivalent.ShouldBeTrue();
    }

    [Theory]
    [InlineData("personId", "eventProperty")]
    [InlineData("name", "eventSourceIdentity")]
    void should_report_a_mapping_the_key_does_not_already_establish(string property, string source) =>
        Assert.Single(Compare(Model("eventSourceIdentity", Mapping(property, source)), Model("eventSourceIdentity")).Differences).Kind.ShouldEqual(SemanticDifferenceKind.Missing);

    [Fact]
    void should_report_a_repeated_key_when_the_key_is_written_twice() =>
        Compare(Model("eventSourceIdentity", Mapping("personId", "eventSourceIdentity"), Mapping("personId", "eventProperty")), Model("eventSourceIdentity")).Differences.Length.ShouldEqual(2);

    static SemanticModelComparison Compare(NormalizedSemanticModel expected, NormalizedSemanticModel actual) => round_trip_model_comparison.Compare(expected, actual);

    static NormalizedSemanticNode Source(string kind) => invocation_mapping_models.Object(("kind", Text(kind)));

    static NormalizedSemanticNode Mapping(string property, string source) => invocation_mapping_models.Object(("name", Text(property)), ("operation", Text("set")), ("source", Source(source)));

    static NormalizedSemanticNode Property(string name, bool key) => invocation_mapping_models.Object(("key", NormalizedSemanticNode.Leaf(key ? "true" : "false")), ("name", Text(name)));

    static NormalizedSemanticModel Model(string key, params NormalizedSemanticNode[] mappings)
    {
        var node = invocation_mapping_models.Object(("label", Text("Person")), ("properties", NormalizedSemanticNode.List([Property("name", false), Property("personId", true)])));
        var graph = invocation_mapping_models.Object(("name", Text("Organization")), ("nodes", NormalizedSemanticNode.List([node])));
        var handler = invocation_mapping_models.Object(("key", Source(key)), ("mappings", NormalizedSemanticNode.List(mappings)));
        var element = invocation_mapping_models.Object(("handlers", NormalizedSemanticNode.List([handler])), ("name", Text("Person")));
        var projection = invocation_mapping_models.Object(("graph", Text("Organization")), ("nodes", NormalizedSemanticNode.List([element])));
        return new(
            invocation_mapping_models.Object(("graphProjections", NormalizedSemanticNode.List([projection])), ("graphs", NormalizedSemanticNode.List([graph]))),
            []);
    }

    static NormalizedSemanticNode Text(string value) => NormalizedSemanticNode.Leaf(JsonSerializer.Serialize(value));
}
