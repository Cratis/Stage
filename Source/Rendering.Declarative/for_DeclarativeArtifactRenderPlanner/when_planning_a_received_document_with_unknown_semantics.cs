// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Declarative.for_DeclarativeArtifactRenderPlanner;

public class when_planning_a_received_document_with_unknown_semantics : given.a_declarative_planner
{
    const string UnknownValue = "opaque-payload";

    const string Document = """
        {"schema":"cratis.screenplay.esm","schemaVersion":1,"languageVersion":"1.2","semanticVersion":"1.2","revision":"rev1:0000000000000000000000000000000000000000000000000000000000000000","application":{"id":"sem1:0000000000000000000000000000000000000000000000000000000000000001","name":"Projects","concepts":[],"types":[],"modules":[]}}
        """;

    int _packReads;
    ArtifactRenderRequest _request = null!;
    ArtifactRenderPlan _plan = null!;

    void Establish()
    {
        var root = JsonNode.Parse(Document)!.AsObject();
        root["application"]!["futureDetail"] = UnknownValue;
        var unrevisioned = root.DeepClone().AsObject();
        unrevisioned.Remove("revision");
        root["revision"] = WireRevision(JsonSerializer.SerializeToUtf8Bytes(unrevisioned)).ToString();
        var result = SemanticEsmLoader.Load(Encoding.UTF8.GetBytes(root.ToJsonString()), new(1, 0, 2));
        var loaded = result.Loaded ?? throw new InvalidOperationException(string.Join("; ", result.Diagnostics.Select(_ => _.Message)));
        loaded.ReceivedDocument!.Unknowns.ShouldNotBeEmpty();
        _request = Request(Profile(Archive())) with
        {
            Model = loaded.Model,
            ExecutionPlan = loaded.Plan,
            Scope = new(ArtifactRenderScopeKind.Application, loaded.Model.Application.Id),
            ReceivedDocument = loaded.ReceivedDocument
        };
    }

    [Fact]
    void should_refuse_without_the_received_document()
    {
        var request = new ArtifactRenderRequest(_request.Model, _request.ExecutionPlan, _request.Profile, _request.Scope);

        var plan = Planner().Plan(request);

        plan.Artifacts.ShouldBeEmpty();
        plan.Diagnostics.Select(_ => _.Code).ShouldEqual([DeclarativeCodes.ProvenanceRequired]);
    }

    void Because() => _plan = Planner(new given.a_test_language(packRead: () => _packReads++)).Plan(_request);

    [Fact] void should_have_no_artifacts() => _plan.Artifacts.ShouldBeEmpty();
    [Fact] void should_refuse_only_for_the_unknown_semantics() => _plan.Diagnostics.Select(_ => _.Code).ShouldEqual([DeclarativeCodes.UnknownSemantics]);
    [Fact] void should_name_the_owner_of_the_unknown_member() => _plan.Diagnostics[0].Artifact.ShouldEqual(_request.Model.Application.Id);
    [Fact] void should_not_echo_the_unknown_value() => _plan.Diagnostics[0].Message.ShouldNotContain(UnknownValue);
    [Fact] void should_not_consult_the_kit_language() => _packReads.ShouldEqual(0);

    // Screenplay's revision calculator is internal. Seal the test document using its wire framing.
    static SemanticRevision WireRevision(ReadOnlySpan<byte> unrevisioned)
    {
        var domain = "Cratis.Screenplay.SemanticRevision.v1"u8;
        var framed = new byte[(2 * sizeof(int)) + domain.Length + unrevisioned.Length];
        BinaryPrimitives.WriteInt32BigEndian(framed, domain.Length);
        domain.CopyTo(framed.AsSpan(sizeof(int)));
        BinaryPrimitives.WriteInt32BigEndian(framed.AsSpan(sizeof(int) + domain.Length), unrevisioned.Length);
        unrevisioned.CopyTo(framed.AsSpan((2 * sizeof(int)) + domain.Length));
        return SemanticRevision.Parse($"rev1:{Convert.ToHexStringLower(SHA256.HashData(framed))}");
    }
}
