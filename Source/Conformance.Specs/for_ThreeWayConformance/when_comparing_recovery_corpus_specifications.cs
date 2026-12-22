// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Conformance.Specs.for_ThreeWayConformance.given;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Rendering.Cratis;
using Cratis.Stage.Specifications;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_ThreeWayConformance;

public class when_comparing_recovery_corpus_specifications : Specification
{
    [Fact]
    public async Task should_compare_unmodified_corpus_including_sourceless_givens_and_settled_redeliveries()
    {
        var corpus = RecoverySpecificationsCorpus.V17;
        var model = SemanticModelSerializer.Deserialize(corpus.EsmBytes.AsSpan());
        var plan = SemanticExecutionPlan.Compile(model).Plan!;
        plan.Specifications.Values.Select(specification => specification.Name).ShouldContainOnly(["RedeliveryCascade", "FilteredRedelivery", "NothingFollowsAppend"]);
        plan.Specifications.Count.ShouldEqual(corpus.SpecificationExpectations.Length);

        // The executor must settle these redeliveries even without explicit source identities.
        string[] sourcelessGivens = ["RedeliveryCascade", "FilteredRedelivery"];
        plan.Specifications.Values.Where(specification => specification.GivenEvents.Any(given => given.EventSource is null))
            .Select(specification => specification.Name).ShouldContainOnly(sourcelessGivens);
        foreach (var expectation in corpus.SpecificationExpectations)
        {
            var specification = plan.Specifications[expectation.Specification];
            var reference = new SemanticSpecificationRunner().Run(plan, specification.Id);
            var stage = (await new SemanticSpecificationExecutor().Run(plan, new([specification.Id]), new())).Results.Single();
            Assert.True(reference.Passed, $"{specification.Name}: {string.Join(';', reference.Failures)}");
            reference.Execution.Kind.ShouldEqual(expectation.Outcome);
            reference.Execution.World.Facts.Length.ShouldEqual(expectation.WorldFactCount!.Value);
            AssertMatchingExecution(Assert.IsType<SemanticAccepted>(reference.Execution), stage, specification.Name);

            var selected = a_recovery_plan.WithSpecification(model, specification);
            var rendered = CratisRendering.Plan(selected, SemanticExecutionPlan.Compile(selected).Plan!, new(ArtifactRenderScopeKind.Application, selected.Application.Id), new("Recovery", "Recovery"));
            rendered.Success.ShouldBeTrue();
            rendered.Outcome.ShouldEqual(ArtifactRenderOutcome.Complete);

            // The generated settlement scenario runs the invoked command and the cascade it sets off; an append nothing observes still cannot settle.
            if (sourcelessGivens.Contains(specification.Name))
            {
                rendered.Refusals.ShouldBeEmpty();
                rendered.Artifacts.SelectMany(artifact => artifact.Sources).ShouldContain(specification.Id);
                continue;
            }

            rendered.Refusals.Single().Artifact.ShouldEqual(specification.Id);
            rendered.Artifacts.SelectMany(artifact => artifact.Sources).ShouldNotContain(specification.Id);
            var refusal = rendered.Diagnostics.Single(diagnostic => diagnostic.Code == "STAGE-ESM-011" && diagnostic.Artifact == specification.Id);
            refusal.Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Warning);
        }
    }

    [Theory]
    [InlineData("single")]
    [InlineData("folder")]
    [InlineData("reordered")]
    [InlineData("relocated")]
    public void should_preserve_the_canonical_source_forms(string name)
    {
        var corpus = RecoverySpecificationsCorpus.V17;
        var form = corpus.SourceForms.Single(form => form.Name == name);
        var catalog = SemanticIdentityCatalogSerializer.Deserialize(form.IdentityCatalogBytes.AsSpan());
        var documents = form.Documents.Select(document => SemanticSourceDocument.Create(catalog.ResolveDocument(document.StableKey), document.StableKey, document.DisplayPath, document.Text));
        var compiled = new SemanticModelCompiler().Compile(corpus.ApplicationName, SemanticDocumentSet.Create([.. documents], catalog));
        Assert.True(compiled.Success, string.Join(';', compiled.Diagnostics));
        compiled.Value.Model.Revision.ShouldEqual(corpus.SemanticRevision);
        byte[] expected = [.. corpus.EsmBytes];
        byte[] actual = [.. SemanticModelSerializer.Serialize(compiled.Value.Model)];
        Assert.Equal(expected, actual);
    }

    static void AssertMatchingExecution(SemanticAccepted reference, SemanticSpecificationRunRecord stage, string name)
    {
        Assert.True(stage.Outcome == SemanticSpecificationOutcome.Passed, $"{name}: {stage.Unsupported?.Details} {string.Join(';', stage.Failures)}");
        Assert.Equal(reference.Facts.Select(fact => fact.EventContract.ToString()), stage.Trace!.Facts.Select(fact => fact.EventContract));
        Assert.Equal(reference.Facts.Select(fact => fact.Route), stage.Trace.Facts.Select(fact => fact.Route));
    }
}
#endif
