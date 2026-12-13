// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_role_declarations.given;

/// <summary>
/// A model whose command authorizes with a role policy, compiled from Screenplay source with and without the roles it declares.
/// </summary>
/// <remarks>
/// The roles are written out of name order and use every part of a declaration: a description, carried roles (a declared one and one
/// Cratis Identity owns) and <c language="text">operator only</c>. Member declares nothing but its name.
/// </remarks>
internal static class a_model_with_roles
{
    internal const string Production = """
        policy Maintainers
          require role "Maintainer" or role "Operator"

        module Payments
          feature Settlement
            slice StateChange SettlePayment
              command SettlePayment
                authorize Maintainers
                paymentId Uuid identifier
                reference String
                produces PaymentSettled
                  for paymentId
                  reference = reference
              event PaymentSettled
                reference String
        """;

    internal const string Source = """
        role Operator
          description "Keeps the service running"
          carries Maintainer
          operator only

        role Maintainer
          description "Runs the organization's workspace"
          carries Member
          carries cratis-identity:access-administrator

        role Member


        """ + Production;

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

    internal static ArtifactRenderPlan Plan(SemanticCompilation compilation) => Plan(compilation.Model, Profile(compilation));

    internal static ArtifactRenderPlan Plan(ExecutableSemanticModel model, ArtifactRenderProfile profile) =>
        new CratisArtifactRenderPlanner().Plan(new(model, SemanticExecutionPlan.Compile(model, []).Plan!, profile, new(ArtifactRenderScopeKind.Application, model.Application.Id)));

    internal static string? Text(ArtifactRenderPlan plan, string path) =>
        plan.Artifacts.SingleOrDefault(artifact => artifact.RelativePath == path) is { } artifact ? Encoding.UTF8.GetString(artifact.Bytes.AsSpan()).ReplaceLineEndings("\n") : null;
}
#endif
