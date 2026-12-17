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

public class with_the_same_name_in_a_plan_without_shared_user_interface : Specification
{
    ExecutableSemanticModel _model = null!;
    ArtifactRenderScope _scope = null!;
    ArtifactRenderPlan _plan = null!;

    void Establish()
    {
        _model = invoice_model.Compile(two_modules.Source("Issue"));
        var slice = _model.Application.Modules.Single(module => module.Name == "Billing").Features.Single().Slices.Single();
        _scope = new(ArtifactRenderScopeKind.Slice, slice.Id);
    }

    void Because() => _plan = invoice_model.Plan(_model, _scope);

    [Fact] void should_not_refuse_the_names() => _plan.Diagnostics.Where(diagnostic => diagnostic.Code == AmbiguousSceneCommandNames.DiagnosticCode).ShouldBeEmpty();
}
