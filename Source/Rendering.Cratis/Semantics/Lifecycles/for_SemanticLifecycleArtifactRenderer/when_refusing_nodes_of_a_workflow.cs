// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Lifecycles.for_LifecycleAdmission.given;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Lifecycles.for_SemanticLifecycleArtifactRenderer;

public class when_refusing_nodes_of_a_workflow : Specification
{
    SemanticCompilation _compilation = null!;
    ArtifactRenderPlan _plan = null!;

    void Establish()
    {
        const string source = a_lifecycle_source.Source;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("InvoiceModel"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("invoices"), "invoices", "Invoices.play", source);
        _compilation = new SemanticModelCompiler().Compile("InvoiceModel", SemanticDocumentSet.Create([document], catalog)).Value!;
    }

    void Because() => _plan = invoice_model.Plan(_compilation.Model);

    [Theory]
    [InlineData("Node 'EachLine'", "foreach EachLine")]
    [InlineData("Approval 'Approve'", "approval Approve")]
    public void should_report_the_refusal_at_the_declaration_of_the_node(string message, string declaration)
    {
        var refusal = Assert.Single(_plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-LIFECYCLE-010" && diagnostic.Message.StartsWith(message, StringComparison.Ordinal));
        var entry = Assert.Single(_compilation.SourceMap.Entries, entry => entry.SemanticId == refusal.Artifact);
        Assert.StartsWith(declaration, a_lifecycle_source.Source.Split('\n')[entry.Span.StartLine - 1].Trim(), StringComparison.Ordinal);
    }
}
