// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Conformance;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip;

public class when_comparing_flat_projection_mappings : Specification
{
    const string FirstTarget = "/application/modules[Projects]/features[Registration]/slices[Lookup]/readModels[Summary]/properties[first]";
    const string SecondTarget = "/application/modules[Projects]/features[Registration]/slices[Lookup]/readModels[Summary]/properties[second]";

    [Fact]
    void should_treat_a_permutation_of_distinct_assignments_as_equivalent()
    {
        var first = Assignment(FirstTarget, "first");
        var second = Assignment(SecondTarget, "second");

        Compare([first, second], [second, first]).IsEquivalent.ShouldBeTrue();
    }

    [Theory]
    [InlineData(SemanticDifferenceKind.Changed)]
    [InlineData(SemanticDifferenceKind.Missing)]
    [InlineData(SemanticDifferenceKind.Unexpected)]
    void should_report_a_changed_missing_or_extra_assignment(SemanticDifferenceKind kind)
    {
        var first = Assignment(FirstTarget, "first");
        var second = Assignment(SecondTarget, "second");
        var comparison = kind switch
        {
            SemanticDifferenceKind.Changed => Compare([first, second], [Assignment(SecondTarget, "third"), first]),
            SemanticDifferenceKind.Missing => Compare([first, second], [first]),
            _ => Compare([first], [second, first])
        };

        var difference = Assert.Single(comparison.Differences);
        difference.Kind.ShouldEqual(kind);
        Assert.Contains($"/mappings[{SecondTarget}]", difference.Path, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_compare_by_index_when_either_side_repeats_a_target(bool bothSidesRepeat)
    {
        var first = Assignment(FirstTarget, "first");
        var second = Assignment(bothSidesRepeat ? FirstTarget : SecondTarget, "second");
        var duplicate = Assignment(FirstTarget, "second");

        var difference = Assert.Single(Compare([first, second], [duplicate, first]).Differences.Where(_ => _.Path.EndsWith("/mappings[0]/source/target", StringComparison.Ordinal)));
        difference.Kind.ShouldEqual(SemanticDifferenceKind.Changed);
    }

    static SemanticModelComparison Compare(NormalizedSemanticNode[] expected, NormalizedSemanticNode[] actual) =>
        round_trip_model_comparison.Compare(Model(expected), Model(actual));

    static NormalizedSemanticNode Assignment(string target, string source) => invocation_mapping_models.Assignment(target, source);

    static NormalizedSemanticModel Model(NormalizedSemanticNode[] mappings)
    {
        var transition = invocation_mapping_models.Object(("mappings", NormalizedSemanticNode.List(mappings)));
        var projection = invocation_mapping_models.Object(("transitions", NormalizedSemanticNode.List([transition])));
        return new(invocation_mapping_models.Object(("projections", NormalizedSemanticNode.Set([new("Summary", projection)]))), []);
    }
}
