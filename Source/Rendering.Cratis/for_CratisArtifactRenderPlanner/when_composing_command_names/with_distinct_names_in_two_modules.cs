// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_composing_command_names.given;
using Cratis.Stage.Rendering.Cratis.Scene;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_composing_command_names;

public class with_distinct_names_in_two_modules : Specification
{
    ExecutableSemanticModel _model = null!;
    ArtifactRenderPlan _plan = null!;

    void Establish() => _model = invoice_model.Compile(two_modules.Source("IssueOrder"));
    void Because() => _plan = invoice_model.Plan(_model);

    [Fact] void should_not_refuse_the_names() => _plan.Diagnostics.Where(diagnostic => diagnostic.Code == AmbiguousSceneCommandNames.DiagnosticCode).ShouldBeEmpty();

    [Fact]
    void should_register_both_commands()
    {
        var bindings = Encoding.UTF8.GetString(_plan.Artifacts.Single(artifact => artifact.RelativePath == SceneBindingsRenderer.RelativePath).Bytes.AsSpan());
        bindings.ShouldContain("\"Issue\": ");
        bindings.ShouldContain("\"IssueOrder\": ");
    }
}
