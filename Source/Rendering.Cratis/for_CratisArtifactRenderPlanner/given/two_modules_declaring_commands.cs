// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text;
using Cratis.Screenplay;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Scene;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;

public class two_modules_declaring_commands : Specification
{
    protected const string BillingKey = "Billing.Invoicing.IssueInvoice.Issue";
    protected const string ShippingKey = "Shipping.Dispatching.IssueLabel.Issue";

    protected ExecutableSemanticModel _model = null!;

    protected static string Source(string billingCommand, string shippingCommand) => $$"""
        module Billing
          feature Invoicing
            slice StateChange IssueInvoice
              command {{billingCommand}}
                invoiceId String identifier
                description String
                produces InvoiceIssued
                  for invoiceId
                  description = description
              event InvoiceIssued
                description String
        module Shipping
          feature Dispatching
            slice StateChange IssueLabel
              command {{shippingCommand}}
                labelId String identifier
                carrier String
                produces LabelIssued
                  for labelId
                  carrier = carrier
              event LabelIssued
                carrier String
        """;

    // Plans the application with the Scene its source authors, as a caller carrying authored screens does.
    protected static ArtifactRenderPlan PlanAuthored(string source)
    {
        var model = invoice_model.Compile(source);
        var scene = StageSceneConversion.Visit(new ScreenplayCompiler().Parse(source).Value!);
        var profile = CratisRendering.CreateProfile(model.Application.Name, new("InvoiceApp", "Invoices"), scene);
        return new CratisArtifactRenderPlanner().Plan(new(model, SemanticExecutionPlan.Compile(model).Plan!, profile, new(ArtifactRenderScopeKind.Application, model.Application.Id)));
    }

    protected static string Text(ArtifactRenderPlan plan, string path) =>
        Encoding.UTF8.GetString(plan.Artifacts.Single(_ => _.RelativePath == path).Bytes.AsSpan());
}
#endif
