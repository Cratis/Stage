// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticVersionFeatureAdmission;

public class when_rendering_a_screen_dialog : Specification
{
    const string Source = """
        module Billing
          feature Invoices
            screen InvoiceList
              title "Invoices"
              on click
                open dialog screen InvoiceDetails
            screen InvoiceDetails
              title "Invoice"
              fits dialog
              on click
                close dialog
            slice StateView Browse
              readmodel Invoice
                invoiceId Uuid key
              query ListInvoices => Invoice[]
              uses screen InvoiceList
              uses screen InvoiceDetails
            slice StateView Audit
              readmodel Entry
                entryId Uuid key
              query ListEntries => Entry[]
        """;

    ArtifactRenderRequest _request = null!;
    SemanticId _browse;
    SemanticId _audit;
    SemanticId _opener;

    async Task Establish()
    {
        var root = Directory.CreateTempSubdirectory("stage-screen-dialog-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "dialogs.play"), Source);
            var result = await SemanticModelLoader.LoadAsync(root.FullName, [], null, "Billing");
            Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
            var loaded = result.Loaded!;
            var model = loaded.Model;
            var slices = model.Application.Modules.Single().Features.Single().Slices;
            _browse = slices.Single(slice => slice.Name == "Browse").Id;
            _audit = slices.Single(slice => slice.Name == "Audit").Id;
            _opener = model.Application.Screens.Single(screen => screen.Name == "InvoiceList").Id;
            _request = new(model, loaded.Plan, CratisRendering.CreateProfile("Billing", new("Billing", "Billing")), new(ArtifactRenderScopeKind.Application, model.Application.Id));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(ArtifactRenderScopeKind.Application)]
    [InlineData(ArtifactRenderScopeKind.Slice)]
    void should_refuse_the_adopted_opener_even_without_parameters(ArtifactRenderScopeKind scope)
    {
        var request = scope == ArtifactRenderScopeKind.Application ? _request : _request with { Scope = new(scope, _browse) };
        var plan = new CratisArtifactRenderPlanner().Plan(request);
        var refusal = Assert.Single(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-094");
        refusal.Artifact.ShouldEqual(_opener);
        refusal.Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Error);
        plan.Artifacts.ShouldBeEmpty();
    }

    [Fact]
    void should_render_an_independent_slice() =>
        new CratisArtifactRenderPlanner().Plan(_request with { Scope = new(ArtifactRenderScopeKind.Slice, _audit) }).Artifacts.ShouldNotBeEmpty();
}
