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
/// A model with audiences, a policy and a part to suspend, compiled from Screenplay source with and without the rehearsals it declares.
/// </summary>
/// <remarks>
/// Staging uses every access gate: who may select it by availability and by policy, and who may narrow availability in it. The command
/// authorizes with the same policy, so the rehearsal and the command share one generated policy.
/// </remarks>
internal static class a_model_with_rehearsals
{
    internal const string Production = """
        audience Preview
          description "Customers trying what comes next"

        audience Rehearsers
          description "May work in rehearsals"

        audience Testers
          description "May try parts on and off in a rehearsal"

        policy RehearsalUsers
          require role "Tester" or role "Developer"

        module Payments
          feature Settlement
            slice StateChange SettlePayment
              command SettlePayment
                authorize RehearsalUsers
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
          available for Rehearsers or Testers
          authorize RehearsalUsers
          overrides narrow for Testers and not Preview
            authorize RehearsalUsers
          grants Preview
          suspends Payments/Settlement

        rehearsal Load-Test
          available for Rehearsers
          overrides widen for Testers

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

    internal static ArtifactRenderPlan Plan(SemanticCompilation compilation, ArtifactRenderProfile profile) => Plan(compilation.Model, profile);

    internal static ArtifactRenderPlan Plan(ExecutableSemanticModel model, ArtifactRenderProfile profile) =>
        new CratisArtifactRenderPlanner().Plan(new(model, SemanticExecutionPlan.Compile(model, []).Plan!, profile, new(ArtifactRenderScopeKind.Application, model.Application.Id)));

    internal static string? Text(ArtifactRenderPlan plan, string path) =>
        plan.Artifacts.SingleOrDefault(artifact => artifact.RelativePath == path) is { } artifact ? Encoding.UTF8.GetString(artifact.Bytes.AsSpan()).ReplaceLineEndings("\n") : null;
}
#endif
