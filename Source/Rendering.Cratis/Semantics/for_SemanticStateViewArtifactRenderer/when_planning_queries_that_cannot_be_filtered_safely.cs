// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateViewArtifactRenderer;

public class when_planning_queries_that_cannot_be_filtered_safely : Specification
{
    ExecutableSemanticModel _fixedFilter = null!;
    ExecutableSemanticModel _membership = null!;
    ArtifactRenderPlan _fixedFilterPlan = null!;
    ArtifactRenderPlan _membershipPlan = null!;

    void Establish()
    {
        var v66 = SemanticModelSerializer.Deserialize(EsmGoldenVectors.Get(66).Bytes.AsSpan());
        _fixedFilter = ExecutableSemanticModel.Create(v66.LanguageVersion, v66.SemanticVersion, new SemanticApplication(
            v66.Application.Id, "Filters", [], [], [v66.Application.Modules.Single(module => module.Name == "ProjectLists")]));
        _membership = SemanticModelSerializer.Deserialize(QueryMembershipFilterCorpus.V67.EsmBytes.AsSpan());
    }

    void Because()
    {
        _fixedFilterPlan = Plan(_fixedFilter);
        _membershipPlan = Plan(_membership);
    }

    [Fact] void should_admit_a_model_with_a_fixed_screen_filter() => _fixedFilterPlan.Success.ShouldBeTrue();

    [Fact]
    void should_refuse_the_generated_membership_query() => AssertRefused(
        _membershipPlan, _membership.Application.Modules.Single().Features.Single().Slices.Single().Queries.Single().Id);

    static ArtifactRenderPlan Plan(ExecutableSemanticModel model)
    {
        const string applicationName = "Filters";
        var application = ExecutableSemanticModel.Create(model.LanguageVersion, model.SemanticVersion, model.Application with { Name = applicationName });
        return new CratisArtifactRenderPlanner().Plan(new(
            application,
            SemanticExecutionPlan.Compile(application, []).Plan,
            CratisRendering.CreateProfile(applicationName, new(applicationName, applicationName)),
            new(ArtifactRenderScopeKind.Application, application.Application.Id)));
    }

    static void AssertRefused(ArtifactRenderPlan plan, SemanticId owner)
    {
        plan.Success.ShouldBeFalse();
        plan.Artifacts.ShouldBeEmpty();
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-016" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Artifact == owner);
    }
}
