// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_rehearsals.given;

/// <summary>
/// A model with an audience and a part to suspend, and the rehearsals Screenplay realizes for it.
/// </summary>
/// <remarks>
/// The Screenplay release Stage compiles with cannot parse a <c language="text">rehearsal</c> declaration yet, so the rehearsals are given in the
/// shape <see cref="RealizedRehearsals.From"/> realizes them in. They correspond to this source:
/// <code language="text">
/// rehearsal Staging
///   description "Against the partners' test systems"
///   grants Preview
///   suspends Payments/Settlement
///
/// rehearsal Demo
///
/// system PartnerApi
///   setting baseUrl in Staging = "https://sandbox.partner.example"
///   setting apiKey in Staging from secret PartnerSandboxKey
/// </code>
/// </remarks>
internal static class a_model_with_rehearsals
{
    internal const string Source = """
        audience Preview
          description "Customers trying what comes next"

        module Payments
          feature Settlement
            slice StateChange SettlePayment
              command SettlePayment
                paymentId Uuid identifier
                reference String
                produces PaymentSettled
                  for paymentId
                  reference = reference
              event PaymentSettled
                reference String
        """;

    internal static RealizedRehearsals Rehearsals { get; } = RealizedRehearsals.Create(
        [
            new("Staging", "Against the partners' test systems", ["Preview"], ["Payments/Settlement"]),
            new("Demo", null, [], [])
        ],
        [
            new("Staging", "PartnerApi", "baseUrl", "https://sandbox.partner.example", null),
            new("Staging", "PartnerApi", "apiKey", null, "PartnerSandboxKey")
        ]);

    internal static SemanticCompilation Compile()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Partners"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("partners"), "partners", "Partners.play", Source);
        var result = new SemanticModelCompiler().Compile("Partners", SemanticDocumentSet.Create([document], catalog));
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        return result.Value!;
    }

    internal static ArtifactRenderProfile Profile(SemanticCompilation compilation) =>
        CratisRendering.WithRealization(CratisRendering.CreateProfile(compilation.Model.Application.Name, new("Partners", "Partners")), compilation);

    internal static ArtifactRenderPlan Plan(SemanticCompilation compilation, ArtifactRenderProfile profile) =>
        new CratisArtifactRenderPlanner().Plan(new(compilation.Model, SemanticExecutionPlan.Compile(compilation.Model, []).Plan!, profile, new(ArtifactRenderScopeKind.Application, compilation.Model.Application.Id)));

    internal static string? Text(ArtifactRenderPlan plan, string path) =>
        plan.Artifacts.SingleOrDefault(artifact => artifact.RelativePath == path) is { } artifact ? Encoding.UTF8.GetString(artifact.Bytes.AsSpan()).ReplaceLineEndings("\n") : null;
}
#endif
