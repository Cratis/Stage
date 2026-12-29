// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Screenplay.Conformance;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip;

public class when_comparing_projection_identifiers : Specification
{
    const string ReadModel = "/application/modules[Projects]/features[Registration]/slices[Lookup]/readModels[Summary]";
    const string Identifier = $"{ReadModel}/properties[id]";
    const string Value = $"{ReadModel}/properties[value]";

    [Theory]
    [InlineData("eventSourceIdentity")]
    [InlineData("eventProperty")]
    void should_treat_an_identifier_mapping_that_repeats_the_key_as_equivalent(string key)
    {
        var value = Mapping(Value, Source("literal"));

        Compare(Model("from", Source(key), value), Model("from", Source(key), Mapping(Identifier, Source(key)), value)).IsEquivalent.ShouldBeTrue();
    }

    [Theory]
    [InlineData(Identifier, "eventProperty", "from")]
    [InlineData(Value, "eventSourceIdentity", "from")]
    [InlineData(Identifier, "eventSourceIdentity", "children")]
    void should_report_a_mapping_the_key_does_not_already_establish(string target, string source, string scope)
    {
        var comparison = Compare(Model(scope, Source("eventSourceIdentity")), Model(scope, Source("eventSourceIdentity"), Mapping(target, Source(source))));

        Assert.Single(comparison.Differences).Kind.ShouldEqual(SemanticDifferenceKind.Unexpected);
    }

    [Fact]
    void should_report_a_repeated_key_when_the_identifier_is_written_twice()
    {
        var key = Source("eventSourceIdentity");

        Compare(Model("from", key), Model("from", key, Mapping(Identifier, key), Mapping(Identifier, Source("eventProperty")))).Differences.Length.ShouldEqual(2);
    }

    static SemanticModelComparison Compare(NormalizedSemanticModel expected, NormalizedSemanticModel actual) => round_trip_model_comparison.Compare(expected, actual);

    static NormalizedSemanticNode Source(string kind) => invocation_mapping_models.Object(("kind", Text(kind)));

    static NormalizedSemanticNode Mapping(string target, NormalizedSemanticNode source) => invocation_mapping_models.Object(
        ("operation", Text("set")), ("source", source), ("target", NormalizedSemanticNode.List([Text($"@{target}")])));

    static NormalizedSemanticNode Property(string id, bool identifier) => invocation_mapping_models.Object(
        ("id", Text(id)), ("identifier", NormalizedSemanticNode.Leaf(identifier ? "true" : "false")));

    static NormalizedSemanticModel Model(string scope, NormalizedSemanticNode key, params NormalizedSemanticNode[] mappings)
    {
        var transition = invocation_mapping_models.Object(
            ("key", invocation_mapping_models.Object(("kind", Text("value")), ("value", key))), ("mappings", NormalizedSemanticNode.List(mappings)));
        var transitions = NormalizedSemanticNode.List([transition]);
        var root = scope == "from" ? transitions : NormalizedSemanticNode.List([invocation_mapping_models.Object(("from", transitions))]);
        var projection = invocation_mapping_models.Object(("scope", invocation_mapping_models.Object((scope, root))));
        var readModel = invocation_mapping_models.Object(
            ("properties", NormalizedSemanticNode.Set([new("id", Property(Identifier, true)), new("value", Property(Value, false))])));
        return new(
            invocation_mapping_models.Object(
                ("projections", NormalizedSemanticNode.Set([new("Summary", projection)])),
                ("readModels", NormalizedSemanticNode.Set([new("Summary", readModel)]))),
            []);
    }

    static NormalizedSemanticNode Text(string value) => NormalizedSemanticNode.Leaf(JsonSerializer.Serialize(value));
}
