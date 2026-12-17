// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_validation_bodies;

public class without_operation_reads
{
    [Theory]
    [InlineData("return context.Value > 0;", 5, true)]
    [InlineData("// context.Tenant and context.CausedBy are not reads.\nreturn context.Value > 0;", 0, false)]
    public void should_validate_without_an_arc_operation(string body, int amount, bool expected)
    {
        var plan = opaque_policy_model.Plan(validation_body_model.Load(validation_body_model.Concept(body)));
        Assert.True(plan.Success, opaque_policy_model.Errors(plan));
        var assembly = opaque_policy_model.Compile(plan);

        Assert.DoesNotContain(assembly.GetTypes(), type => string.Equals(type.FullName, "Invoices.TypedContexts.RuleContextValues", StringComparison.Ordinal) || string.Equals(type.FullName, "Invoices.TypedContexts.TenantId", StringComparison.Ordinal) || string.Equals(type.FullName, "Invoices.TypedContexts.CausedBy", StringComparison.Ordinal));
        Assert.Equal(expected, validation_body_model.Validate(assembly, "Amount", (decimal)amount).IsValid);
    }
}
#endif
