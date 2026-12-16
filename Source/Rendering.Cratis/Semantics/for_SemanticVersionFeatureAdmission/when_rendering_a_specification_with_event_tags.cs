// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticVersionFeatureAdmission;

public class when_rendering_a_specification_with_event_tags : Specification
{
    [Theory]
    [InlineData("tag audit")]
    [InlineData("no tags")]
    void should_refuse_the_specification_when_it_requires_an_exact_tag_list(string assertion)
    {
        var request = Request(assertion);
        var plan = new CratisArtifactRenderPlanner().Plan(request);
        var refusal = Assert.Single(plan.Diagnostics, diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);
        refusal.Code.ShouldEqual("STAGE-ESM-095");
        refusal.Artifact.ShouldEqual(request.Model.Application.Modules.Single().Features.Single().Slices.Single().Specifications.Single().Id);
        plan.Artifacts.ShouldBeEmpty();
    }

    [Fact]
    void should_render_a_specification_without_a_tag_assertion()
    {
        var plan = new CratisArtifactRenderPlanner().Plan(Request(string.Empty));
        plan.Artifacts.ShouldNotBeEmpty();
    }

    static ArtifactRenderRequest Request(string assertion)
    {
        var source = $$"""
            module Billing
              feature Invoices
                slice StateChange Reporting
                  command Report
                    id Uuid identifier
                    produces Reported
                      for id
                      tag audit
                  event Reported
                  specification Reports
                    when Report
                      for "9c858901-8a57-4791-81fe-4c455b099bc9"
                      id = "9c858901-8a57-4791-81fe-4c455b099bc9"
                    then Reported
                      for "9c858901-8a57-4791-81fe-4c455b099bc9"
                      {{assertion}}
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Billing"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("model"), "model", "Model.play", source);
        var compilation = new SemanticModelCompiler().Compile("Billing", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var model = compilation.Value.Model;
        var plan = SemanticExecutionPlan.Compile(model).Plan;
        Assert.NotNull(plan);
        return new(model, plan, CratisRendering.CreateProfile("Billing", new("Billing", "Billing")), new(ArtifactRenderScopeKind.Application, model.Application.Id));
    }
}
