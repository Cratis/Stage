// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_composing_command_names.given;
using Cratis.Stage.Rendering.Cratis.Scene;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_composing_command_names;

public class with_the_same_name_in_two_modules : Specification
{
    ExecutableSemanticModel _model = null!;
    ArtifactRenderPlan _plan = null!;

    void Establish() => _model = invoice_model.Compile(two_modules.Source("Issue"));
    void Because() => _plan = invoice_model.Plan(_model);

    [Fact] void should_refuse_the_plan() => _plan.Success.ShouldBeFalse();

    [Fact]
    void should_name_the_ambiguous_command()
    {
        var diagnostic = _plan.Diagnostics.Single(diagnostic => diagnostic.Code == AmbiguousSceneCommandNames.DiagnosticCode);
        diagnostic.Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Error);
        diagnostic.Message.ShouldContain("'Issue'");
        diagnostic.Message.ShouldContain("Billing.Invoicing.IssueInvoice");
        diagnostic.Message.ShouldContain("Shipping.Orders.IssueOrder");
    }

    [Fact]
    void should_emit_no_shared_user_interface()
    {
        string[] sharedUserInterface =
        [
            SceneBindingsRenderer.RelativePath,
            StageModuleRenderer.RelativePath,
            StageSceneDocument.RelativePath,
            SceneCompositionInput.RelativePath
        ];
        _plan.Artifacts.Any(artifact => sharedUserInterface.Contains(artifact.RelativePath, StringComparer.Ordinal)).ShouldBeFalse();
    }
}
