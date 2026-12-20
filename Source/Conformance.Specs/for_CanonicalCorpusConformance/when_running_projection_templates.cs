// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Conformance.Specs.for_CanonicalCorpusConformance.given;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Specifications;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_CanonicalCorpusConformance;

public class when_running_projection_templates
{
    static conformance_vector Vector => canonical_corpus_vectors.All.Single(vector =>
        vector.Name == $"{nameof(ProjectionTemplatesCorpus)}.{nameof(ProjectionTemplatesCorpus.V68)}");

    [Theory]
    [InlineData("FullName", false)]
    [InlineData("EmptyName", false)]
    [InlineData("EmptyName", true)]
    public async Task should_pass_the_projection_expectations(string name, bool nullLastName)
    {
        var model = Vector.Model;
        if (nullLastName)
        {
            model = ChangeSlices(model, slice => slice with
            {
                Specifications = [.. slice.Specifications.Select(specification => specification.Name != name ? specification : WithNullLastName(specification))]
            });
        }
        var plan = SemanticExecutionPlan.Compile(model, []).Plan!;
        var specification = Assert.Single(plan.Specifications.Values, specification => specification.Name == name);

        var report = await new SemanticSpecificationExecutor().Run(plan, new([specification.Id]), new());

        var result = Assert.Single(report.Results);
        Assert.Equal(specification.Id.ToString(), result.SpecificationId);
        Assert.True(result.Outcome == SemanticSpecificationOutcome.Passed, $"{result.Outcome}: {result.Unsupported?.Details}");
    }

    [Theory]
    [InlineData(conformance_surface.Loader)]
    [InlineData(conformance_surface.Executor)]
    [InlineData(conformance_surface.Host)]
    [InlineData(conformance_surface.Renderer)]
    public async Task should_match_the_conformance_baseline(conformance_surface surface)
    {
        var expected = expected_conformance_table.Load().Vectors[Vector.Name][surface];
        var actual = await conformance_outcomes.Execute(surface, Vector);

        Assert.True(expected.Outcome == actual.Outcome, $"{actual.Outcome}: {string.Join(", ", actual.Refusals)}");
        Assert.Equal(expected.Refusals.Select(refusal => refusal.Fingerprint), actual.Refusals);
    }

    [Fact]
    public void should_refuse_an_occurrence_hole() =>
        Assert.Throws<InvalidSemanticContract>(() => WithContextHole("occurred"));

    [Fact]
    public void should_report_a_diagnostic_for_context_the_renderer_cannot_preserve()
    {
        var render = conformance_outcomes.RenderPlan(Vector with { Model = WithContextHole("sequenceNumber"), Corpus = null });

        Assert.NotNull(render);
        Assert.Contains(render.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-017");
    }

    static SemanticSpecification WithNullLastName(SemanticSpecification specification)
    {
        var given = specification.GivenEvents.Single();
        var value = given.Values.Single(value => value.Value is SemanticTextValue { Value.Length: 0 });
        return specification with { GivenEvents = [given with { Values = given.Values.Replace(value, value with { Value = SemanticValue.Null }) }] };
    }

    static ExecutableSemanticModel WithContextHole(string path) => ChangeSlices(Vector.Model, slice => slice with
    {
        Projections = [.. slice.Projections.Select(projection => projection with { Scope = WithContextHole(projection.Scope!, path) })]
    });

    static SemanticProjectionScope WithContextHole(SemanticProjectionScope scope, string path)
    {
        var contribution = scope.From[0];
        var mapping = contribution.Mappings[0] with
        {
            Source = new SemanticProjectionTemplate([new(null, new SemanticProjectionEventContextValue(path))])
        };
        return scope with { From = scope.From.SetItem(0, contribution with { Mappings = contribution.Mappings.SetItem(0, mapping) }) };
    }

    static ExecutableSemanticModel ChangeSlices(ExecutableSemanticModel model, Func<SemanticSlice, SemanticSlice> change) =>
        ExecutableSemanticModel.Create(model.LanguageVersion, model.SemanticVersion, model.Application with
        {
            Modules = [.. model.Application.Modules.Select(module => module with
            {
                Features = [.. module.Features.Select(feature => feature with { Slices = [.. feature.Slices.Select(change)] })]
            })]
        });
}
#endif
