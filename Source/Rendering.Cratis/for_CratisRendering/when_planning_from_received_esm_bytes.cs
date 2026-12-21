// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisRendering;

public class when_planning_from_received_esm_bytes
{
    const string UnknownName = "futureDetail";
    const string UnknownValue = "opaque-payload";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void should_degrade_only_for_nonsecurity_unknowns_on_selected_owners(bool selected)
    {
        var (bytes, revision) = NewerMinor((capture, projection) => (selected ? capture : projection)[UnknownName] = UnknownValue);
        var loaded = SemanticEsmLoader.Load(bytes, new(32, 0, 1));

        var result = Plan(loaded);

        var received = loaded.Loaded!.ReceivedDocument!;
        received.CopyBytes().SequenceEqual(bytes).ShouldBeTrue();
        var note = loaded.Notes.Single(diagnostic => diagnostic.Code == "STAGE-PLAN-034");
        note.Severity.ShouldEqual(DiagnosticSeverity.Warning);
        note.Message.ShouldNotContain(UnknownValue);
        result.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == note.Code);
        result.Revision.ShouldEqual((SemanticRevision?)revision);
        var plan = result.Plan!;
        plan.SemanticRevision.ShouldEqual(revision);
        plan.InputVersions.ShouldEqual(new ArtifactRenderVersionPair(new(32, 1), new(32, 1)));
        plan.CanPublishArtifacts.ShouldBeTrue();
        plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Degraded);
        plan.PlanEvidence.ShouldContain(gap => gap.Diagnostic.Code == ArtifactRenderDegradationCodes.NewerEsmWithinDeclaredRange);
        plan.PlanEvidence.Count(gap => gap.Diagnostic.Code == ArtifactRenderDegradationCodes.UnknownOwnerMember).ShouldEqual(selected ? 1 : 0);
    }

    [Fact]
    public void should_refuse_an_unknown_identity_mapping_even_on_an_unselected_owner()
    {
        var (bytes, _) = NewerMinor((_, projection) => projection["scope"]!["from"]![0]!["key"]![UnknownName] = UnknownValue);
        var loaded = SemanticEsmLoader.Load(bytes, new(32, 0, 1));

        var result = Plan(loaded);

        var unknown = loaded.Loaded!.ReceivedDocument!.Unknowns.Single();
        unknown.IsSecurityRelevant.ShouldBeTrue();
        result.Plan!.CanPublishArtifacts.ShouldBeFalse();
        result.Artifacts.ShouldBeEmpty();
        var refusal = result.Diagnostics.Single(diagnostic => diagnostic.Code == "STAGE-ESM-016");
        refusal.Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Error);
        refusal.Artifact.ShouldEqual(unknown.Owner);
        refusal.Message.ShouldNotContain(UnknownValue);
    }

    static CratisPlanResult Plan(SemanticModelLoadResult loaded)
    {
        loaded.Success.ShouldBeTrue();
        return CratisRendering.PlanFrom(
            loaded.Loaded!,
            new([PlanSelectionEntry.Slice("Sales", "Orders", "ReceiveOrders")]),
            new("Orders", "Orders", "Orders"));
    }

    static (byte[] Bytes, SemanticRevision Revision) NewerMinor(Action<JsonNode, JsonNode> extend)
    {
        var root = JsonNode.Parse(EsmGoldenVectors.Get(32).Bytes.AsSpan())!.AsObject();
        var slices = root["application"]!["modules"]![0]!["features"]![0]!["slices"]!.AsArray();
        var translation = slices.Single(slice => (string?)slice!["name"] == "ReceiveOrders")!;
        translation["specifications"]!.AsArray().Clear();
        var capture = translation["captures"]![0]!;
        var projection = slices.Single(slice => (string?)slice!["name"] == "OrderState")!["projections"]![0]!;
        extend(capture, projection);
        root["languageVersion"] = "32.1";
        root["semanticVersion"] = "32.1";
        var unrevisioned = root.DeepClone().AsObject();
        unrevisioned.Remove("revision");
        var revision = WireRevision(JsonSerializer.SerializeToUtf8Bytes(unrevisioned));
        root["revision"] = revision.ToString();
        return (Encoding.UTF8.GetBytes(root.ToJsonString()), revision);
    }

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
