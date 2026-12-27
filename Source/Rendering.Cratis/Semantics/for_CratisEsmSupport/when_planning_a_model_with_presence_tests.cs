// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Rendering.Cratis.Semantics.for_CratisEsmSupport.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_CratisEsmSupport;

public class when_planning_a_model_with_presence_tests : Specification
{
    [Theory]
    [MemberData(nameof(a_guarded_presence_model.Policies), MemberType = typeof(a_guarded_presence_model))]
    public void should_compile_policies_using_either_caller_detail(string operation, string requirement)
    {
        foreach (var detail in new[] { "$identity.userName", "$identity.id" })
        {
            var model = a_guarded_presence_model.Compile(operation, requirement, detail);
            model.SemanticVersion.ShouldEqual(SemanticVersion.V88);
            var plan = invoice_model.Plan(model);
            var diagnostics = plan.Diagnostics.Select(diagnostic => $"{diagnostic.Code} {diagnostic.Message}").ToArray();
            diagnostics.ShouldBeEmpty();
            plan.Success.ShouldBeTrue();
            RenderedOutput.Errors(member_collision_model.Files(plan)).ShouldBeEmpty();
        }
    }

    [Fact]
    public void should_plan_no_files_for_a_time_of_day()
    {
        var model = a_guarded_presence_model.CompileWithTime();
        model.SemanticVersion.ShouldEqual(SemanticVersion.V88);
        var plan = invoice_model.Plan(model);
        plan.Success.ShouldBeFalse();
        plan.Artifacts.ShouldBeEmpty();
        plan.Diagnostics.Any(diagnostic => diagnostic.Code == "STAGE-ESM-016" && diagnostic.Message.Contains("Time", StringComparison.Ordinal)).ShouldBeTrue();
    }
}
