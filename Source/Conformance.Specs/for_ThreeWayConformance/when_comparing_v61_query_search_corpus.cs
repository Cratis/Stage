// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Rendering.Cratis;
using Cratis.Stage.Specifications;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_ThreeWayConformance;

public class when_comparing_v61_query_search_corpus : Specification
{
    // The narrowing-policy specification is a separate capability (a protected collection with no filter) and is recorded in the matrix, not here.
    const string NarrowingSpecification = "PolicyIsCaseSensitive";

    [Fact]
    public async Task should_search_the_way_the_reference_does()
    {
        var vector = QueryTextSearchCorpus.V61;
        var model = SemanticModelSerializer.Deserialize(vector.EsmBytes.AsSpan());
        var plan = SemanticExecutionPlan.Compile(model).Plan;
        var stage = await new SemanticSpecificationExecutor().Run(plan, new([.. plan.Specifications.Keys]), new());

        foreach (var expectation in vector.SpecificationExpectations.Where(expectation => plan.Specifications[expectation.Specification].Name != NarrowingSpecification))
        {
            var reference = new SemanticSpecificationRunner().Run(plan, expectation.Specification);
            reference.Passed.ShouldEqual(expectation.Passed);
            var result = stage.Results.Single(result => result.SpecificationId == expectation.Specification.ToString());
            result.Outcome.ShouldEqual(reference.Passed ? SemanticSpecificationOutcome.Passed : SemanticSpecificationOutcome.Failed);
        }
    }

    [Fact]
    public void should_render_the_search_argument_as_a_folded_ordinal_match_over_a_queryable()
    {
        var vector = QueryTextSearchCorpus.V61;
        var model = SemanticModelSerializer.Deserialize(vector.EsmBytes.AsSpan());
        var plan = SemanticExecutionPlan.Compile(model).Plan;

        var rendered = CratisRendering.Plan(model, plan, new(ArtifactRenderScopeKind.Application, model.Application.Id), new("V61", "V61"));

        var codes = rendered.Diagnostics.Select(diagnostic => diagnostic.Code).ToArray();
        codes.ShouldNotContain("STAGE-ESM-010");
        codes.ShouldNotContain("STAGE-ESM-016");
        var source = string.Join('\n', rendered.Artifacts.Select(artifact => Encoding.UTF8.GetString(artifact.Bytes.AsSpan())));
        source.ShouldContain("string? search = null");
        source.ShouldContain("IQueryable<");
        source.ShouldContain("ToLowerInvariant()");
        source.ShouldContain("StringComparison.Ordinal");
    }
}
