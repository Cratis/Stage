// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering.Model;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Contracts.Rendering.for_ArtifactRenderPlan;

public class when_creating_from_a_received_document : given.an_artifact_render_request
{
    const string WireRevision = "rev1:be55a26dcc758d1f35d40dd4066715465308b48fca88736e78decf6a0667132f";
    static readonly ArtifactRenderVersionPair _wireVersions = new(new(1, 1), new(1, 1));

    ArtifactRenderPlan _plan = null!;

    void Establish()
    {
        const string document = $$$"""
            {"schema":"cratis.screenplay.esm","schemaVersion":1,"languageVersion":"1.1","semanticVersion":"1.1","revision":"{{{WireRevision}}}","application":{"id":"sem1:0000000000000000000000000000000000000000000000000000000000000001","name":"Projects","concepts":[],"types":[],"modules":[]}}
            """;
        var loaded = SemanticEsmLoader.Load(Encoding.UTF8.GetBytes(document), new(1, 0, 1)).Loaded!;
        _request = _request with
        {
            Model = loaded.Model,
            ExecutionPlan = loaded.Plan,
            Scope = new(ArtifactRenderScopeKind.Application, loaded.Model.Application.Id),
            ReceivedDocument = loaded.ReceivedDocument
        };
    }

    void Because() => _plan = ArtifactRenderPlan.Create(_request, [], []);

    [Fact] void should_identify_the_wire_document() => _plan.SemanticRevision.ShouldEqual(SemanticRevision.Parse(WireRevision));
    [Fact] void should_report_the_wire_version_pair() => _plan.InputVersions.ShouldEqual(_wireVersions);

    [Fact]
    public void should_export_the_wire_identity_in_the_render_model()
    {
        var source = RenderModelBuilder.Build(_request).Source;
        source.ShouldEqual(new RenderModelSource(_request.Model.Application.Id, SemanticRevision.Parse(WireRevision), _wireVersions.Language, _wireVersions.Semantics, null));
    }
}
