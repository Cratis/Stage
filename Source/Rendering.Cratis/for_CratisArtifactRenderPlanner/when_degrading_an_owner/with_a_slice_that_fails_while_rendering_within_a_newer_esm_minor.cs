// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Reflection;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner;

public class with_a_slice_that_fails_while_rendering_within_a_newer_esm_minor : Specification
{
    ArtifactRenderRequest _request = null!;
    ArtifactRenderPlan _plan = null!;

    void Establish()
    {
        _request = when_refusing_generated_source_finalization.FinalizerRequest("var nameof = readModels; return nameof;");
        var model = _request.Model with { };
        Replace(model, "LanguageVersion", new LanguageVersion(32, 1));
        Replace(model, "SemanticVersion", new SemanticVersion(32, 1));
        _request = _request with { Model = model };
    }

    void Because() => _plan = new CratisArtifactRenderPlanner().Plan(_request);

    [Fact] void should_refuse_the_whole_render() => _plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Refused);
    [Fact] void should_keep_the_slice_failure_as_an_error() => _plan.Diagnostics.Any(diagnostic => diagnostic.Code == "STAGE-CSHARP-IMPORT" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error).ShouldBeTrue();
    [Fact] void should_keep_the_range_warning() => _plan.Diagnostics.Any(diagnostic => diagnostic.Code == ArtifactRenderDegradationCodes.NewerEsmWithinDeclaredRange).ShouldBeTrue();
    [Fact] void should_not_publish_artifacts() => _plan.Artifacts.ShouldBeEmpty();
    [Fact] void should_not_publish_omission_refusals() => _plan.Refusals.ShouldBeEmpty();

    static void Replace<T>(T node, string property, object value)
        where T : class => typeof(T).GetField($"<{property}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(node, value);
}
