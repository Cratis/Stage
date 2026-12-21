// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Declarative.for_DeclarativeArtifactRenderPlanner;

public class when_planning_a_received_document_of_another_model : given.a_declarative_planner
{
    const string Document = """
        {"schema":"cratis.screenplay.esm","schemaVersion":1,"languageVersion":"1.1","semanticVersion":"1.1","revision":"rev1:be55a26dcc758d1f35d40dd4066715465308b48fca88736e78decf6a0667132f","application":{"id":"sem1:0000000000000000000000000000000000000000000000000000000000000001","name":"Projects","concepts":[],"types":[],"modules":[]}}
        """;

    int _packReads;
    ArtifactRenderRequest _request = null!;
    Exception _result = null!;

    void Establish()
    {
        var received = SemanticEsmLoader.Load(Encoding.UTF8.GetBytes(Document), new(1, 0, 1)).Loaded!.ReceivedDocument;
        _request = Request(Profile(Archive())) with { ReceivedDocument = received };
    }

    void Because() => _result = Catch.Exception(() => Planner(new given.a_test_language(packRead: () => _packReads++)).Plan(_request));

    [Fact] void should_refuse_the_request() => _result.ShouldBeOfExactType<InvalidArtifactRenderContract>();
    [Fact] void should_not_consult_the_language() => _packReads.ShouldEqual(0);
}
