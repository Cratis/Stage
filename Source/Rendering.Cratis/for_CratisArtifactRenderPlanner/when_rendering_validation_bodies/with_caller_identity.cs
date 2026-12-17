// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Arc.Validation;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_validation_bodies;

public class with_caller_identity
{
    [Fact]
    public void should_fail_closed_without_an_arc_operation()
    {
        var plan = opaque_policy_model.Plan(validation_body_model.Load(NamedRule()));
        Assert.True(plan.Success, opaque_policy_model.Errors(plan));
        var assembly = opaque_policy_model.Compile(plan);
        var id = Activator.CreateInstance(assembly.GetTypes().Single(type => type.Name == "OrderId"), Guid.Empty);

        Assert.Throws<OperationSnapshotUnavailable>(() => validation_body_model.Validate(assembly, "PlaceOrder", id!, "untrusted-subject"));
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "")]
    [InlineData(false, "        given caller\n          authenticated\n          id \"clerk-1\"\n")]
    public void should_omit_command_specifications_without_an_arc_subject(bool givenIdentity, string callerFixture)
    {
        var scenario = validation_body_model.AcceptingSpecification(givenIdentity)
            .Replace("        when PlaceOrder", callerFixture + "        when PlaceOrder", StringComparison.Ordinal)
            .Replace("amount = 5", "amount = \"other\"", StringComparison.Ordinal);
        var loaded = validation_body_model.Load(NamedRule() + scenario);
        var specification = loaded.Model.Application.Modules.Single().Features.Single().Slices.Single().Specifications.Single();
        var plan = opaque_policy_model.Plan(loaded);

        Assert.True(plan.Success, opaque_policy_model.Errors(plan));
        Assert.Contains(plan.Refusals, refusal => refusal.Artifact == specification.Id);
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Artifact == specification.Id && diagnostic.Code == "STAGE-ESM-011");
    }

    static string NamedRule() => validation_body_model.Command("return context.CausedBy.Subject != ((string)context.Value);")
        .Replace("amount Decimal", "amount String", StringComparison.Ordinal);
}
#endif
