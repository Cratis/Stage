// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;

namespace Cratis.Stage.Api.for_SceneSynthesizer.given;

public class two_slices_sharing_a_command_name : Specification
{
    protected ExecutableSemanticModel _model = null!;

    void Establish()
    {
        const string source = """
            module Billing
              feature Sales
                slice StateChange IssueInvoice
                  command Issue
                    invoiceId Uuid identifier
                    returns invoiceId
            module Shipping
              feature Dispatch
                slice StateChange IssueInvoice
                  command Issue
                    parcelCount Int
                    returns parcelCount
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Orders"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("model"), "model", "model.play", source);
        var compilation = new SemanticModelCompiler().Compile("Orders", SemanticDocumentSet.Create([document], catalog));
        compilation.Success.ShouldBeTrue();
        _model = compilation.Value.Model;
    }
}
