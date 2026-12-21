// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering.Model;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Contracts.Rendering.for_ArtifactRenderPlan;

public class when_creating_from_a_received_document_of_another_model : given.an_artifact_render_request
{
    Exception _plan = null!;
    Exception _renderModel = null!;

    void Establish()
    {
        const string document = """
            {"schema":"cratis.screenplay.esm","schemaVersion":1,"languageVersion":"1.1","semanticVersion":"1.1","revision":"rev1:be55a26dcc758d1f35d40dd4066715465308b48fca88736e78decf6a0667132f","application":{"id":"sem1:0000000000000000000000000000000000000000000000000000000000000001","name":"Projects","concepts":[],"types":[],"modules":[]}}
            """;
        var received = SemanticEsmLoader.Load(Encoding.UTF8.GetBytes(document), new(1, 0, 1)).Loaded!.ReceivedDocument;

        var application = new SemanticApplication(SemanticId.Create(SemanticAddress.ForApplication(ApplicationIdentity.Create("Billing"))), "Billing", [], [], []);
        var model = ExecutableSemanticModel.Create(LanguageVersion.V1, SemanticVersion.V1, application);
        _request = _request with
        {
            Model = model,
            ExecutionPlan = SemanticExecutionPlan.Compile(model).Plan,
            Scope = new(ArtifactRenderScopeKind.Application, application.Id),
            ReceivedDocument = received
        };
    }

    void Because()
    {
        _plan = Catch.Exception(() => ArtifactRenderPlan.Create(_request, [], []));
        _renderModel = Catch.Exception(() => RenderModelBuilder.Build(_request));
    }

    [Fact] void should_refuse_the_plan() => _plan.ShouldBeOfExactType<InvalidArtifactRenderContract>();
    [Fact] void should_refuse_the_render_model() => _renderModel.ShouldBeOfExactType<InvalidArtifactRenderContract>();
}
