// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Rendering.Cratis.Semantics.for_CratisEsmSupport.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_CratisEsmSupport;

// ESM v88 also carries members of the versions before it that Stage refuses. Admitting the version must not admit those members.
public class when_planning_a_model_with_presence_tests : Specification
{
    [Theory]
    [MemberData(nameof(a_guarded_presence_model.Policies), MemberType = typeof(a_guarded_presence_model))]
    public void should_plan_no_files_for_a_policy_that_uses_the_callers_user_name(string operation, string requirement)
    {
        var refused = a_guarded_presence_model.Compile(operation, requirement, "$identity.userName");
        refused.SemanticVersion.ShouldEqual(SemanticVersion.V88);
        var refusal = invoice_model.Plan(refused);
        refusal.Success.ShouldBeFalse();
        refusal.Artifacts.ShouldBeEmpty();
        refusal.Diagnostics.Any(diagnostic => diagnostic.Code == "STAGE-ESM-016" && diagnostic.Message.Contains("$identity.userName", StringComparison.Ordinal) && diagnostic.Message.Contains("#1547", StringComparison.Ordinal)).ShouldBeTrue();

        var admitted = a_guarded_presence_model.Compile(operation, requirement, "$identity.id");
        admitted.SemanticVersion.ShouldEqual(SemanticVersion.V88);
        var plan = invoice_model.Plan(admitted);
        var diagnostics = plan.Diagnostics.Select(diagnostic => $"{diagnostic.Code} {diagnostic.Message}").ToArray();
        diagnostics.ShouldBeEmpty();
        plan.Success.ShouldBeTrue();
        RenderedOutput.Errors(member_collision_model.Files(plan)).ShouldBeEmpty();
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
