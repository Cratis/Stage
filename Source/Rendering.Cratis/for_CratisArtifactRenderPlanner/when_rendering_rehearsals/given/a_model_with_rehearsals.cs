// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_rehearsals.given;

/// <summary>
/// A model with an audience and a part to suspend, compiled from Screenplay source with and without the rehearsals it declares.
/// </summary>
internal static class a_model_with_rehearsals
{
    internal const string Production = """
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

    internal const string Source = Production + """


        secret PartnerKey

        secret PartnerSandboxKey

        system PartnerApi
          ability Settle
            reference String
          setting baseUrl = "https://api.partner.example"
          setting baseUrl in Staging = "https://sandbox.partner.example"
          setting apiKey from secret PartnerKey
          setting apiKey in Staging from secret PartnerSandboxKey

        rehearsal Staging
          description "Against the partners' test systems"
          grants Preview
          suspends Payments/Settlement

        rehearsal Demo
        """;

    internal static SemanticCompilation Compile(string source = Source)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Partners"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("partners"), "partners", "Partners.play", source);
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
