// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_rendering_around_colliding_slices : Specification
{
    const string First = "    slice StateChange Correct\n      command CorrectInvoice\n        correctionId String identifier\n        produces InvoiceCorrected\n          for correctionId\n      event InvoiceCorrected\n";
    const string Second = "    slice StateChange correct\n      command AmendInvoice\n        amendmentId String identifier\n        produces InvoiceAmended\n          for amendmentId\n      event InvoiceAmended\n";
    ArtifactRenderPlan _plan = null!;
    ArtifactRenderPlan _swapped = null!;

    void Because()
    {
        var source = invoice_model.Source("String", invoice_model.TextSource, invoice_model.OtherTextSource) + "\n";
        _plan = invoice_model.Plan(invoice_model.Compile(source + First + Second));
        _swapped = invoice_model.Plan(invoice_model.Compile(source + Second + First));
    }

    [Fact] void should_render_a_degraded_plan() => _plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Degraded);
    [Fact] void should_keep_the_independent_slice() => _plan.Artifacts.Any(artifact => artifact.RelativePath == "Billing/Invoicing/Issue/Issue.cs").ShouldBeTrue();
    [Fact] void should_render_neither_colliding_slice() => _plan.Artifacts.Any(artifact => artifact.RelativePath.StartsWith("Billing/Invoicing/Correct/", StringComparison.OrdinalIgnoreCase)).ShouldBeFalse();
    [Fact] void should_name_the_code_path_and_both_owners() => _plan.Degradations.Any(degradation => degradation.Diagnostic.Code == "STAGE-DEGRADE-002" && new[] { "STAGE-CRATIS-004", "Billing/Invoicing/Correct/", "Billing.Invoicing.Correct'", "Billing.Invoicing.correct'" }.All(part => degradation.Diagnostic.Message.Contains(part, StringComparison.Ordinal))).ShouldBeTrue();
    [Fact] void should_not_depend_on_declaration_order() => _swapped.Refusals.Select(refusal => (refusal.Artifact, refusal.Kind, string.Join(',', refusal.Codes))).ShouldEqual(_plan.Refusals.Select(refusal => (refusal.Artifact, refusal.Kind, string.Join(',', refusal.Codes))));
}
