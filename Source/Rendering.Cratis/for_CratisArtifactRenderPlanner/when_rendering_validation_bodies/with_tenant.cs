// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Arc.Validation;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_validation_bodies;

public class with_tenant
{
    [Fact]
    public void should_fail_closed_for_a_command_iterator_without_an_arc_operation()
    {
        var source = validation_body_model.IteratorCommand("if (context.Tenant.Value == \"denied\") yield return \"Tenant rejected\";");
        var plan = opaque_policy_model.Plan(validation_body_model.Load(source));
        Assert.True(plan.Success, opaque_policy_model.Errors(plan));
        var assembly = opaque_policy_model.Compile(plan);

        Assert.Throws<OperationSnapshotUnavailable>(() => validation_body_model.Validate(assembly, "PlaceOrder", 5m, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void should_fail_closed_for_a_concept_rule_without_an_arc_operation()
    {
        var source = validation_body_model.Concept("return context.Tenant != global::Invoices.TypedContexts.TenantId.NotSet;");
        var plan = opaque_policy_model.Plan(validation_body_model.Load(source));
        Assert.True(plan.Success, opaque_policy_model.Errors(plan));
        var assembly = opaque_policy_model.Compile(plan);

        Assert.Throws<OperationSnapshotUnavailable>(() => validation_body_model.Validate(assembly, "Amount", 5m));
    }

    [Fact]
    public void should_omit_command_specifications_that_reach_a_tenant_reading_concept()
    {
        var source = validation_body_model.Concept("return context.Tenant.Value != \"denied\";");
        var loaded = validation_body_model.Load(source + validation_body_model.AcceptingSpecification());
        var specification = loaded.Model.Application.Modules.Single().Features.Single().Slices.Single().Specifications.Single();
        var plan = opaque_policy_model.Plan(loaded);

        Assert.True(plan.Success, opaque_policy_model.Errors(plan));
        Assert.Contains(plan.Refusals, refusal => refusal.Artifact == specification.Id);
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Artifact == specification.Id && diagnostic.Code == "STAGE-ESM-011");
    }
}
#endif
