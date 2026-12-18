// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_body_carrying_command_handlers;

public class with_possible_events : Specification
{
    [Fact]
    void should_get_the_v35_result_contract_from_the_compiler()
    {
        var request = handler_model.PossibleRequest();
        request.Model.SemanticVersion.ShouldEqual(SemanticVersion.V35);
        request.ImplementationRequirements.Single().ResultVersion.ShouldEqual(2u);
        request.TypedContextDescriptors.Single().Result!.ResultVersion.ShouldEqual(2u);
    }

    [Fact]
    void should_render_a_void_body_and_a_single_result_batch()
    {
        var plan = handler_model.Plan(handler_model.PossibleRequest());
        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        var source = string.Join('\n', plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal)).Select(artifact => Encoding.UTF8.GetString(artifact.Bytes.AsSpan())));
        Assert.Contains("private static void HandlePlaceOrder", source, StringComparison.Ordinal);
        Assert.Contains("IEnumerable<EventForEventSourceId> Handle()", source, StringComparison.Ordinal);
        Assert.Contains(handler_model.PossibleBody, source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("result.Add(new LinePlaced());", "STAGE-ESM-019")]
    [InlineData("result.Add(context.Command.OrderId, new OrderStarted());", "STAGE-ESM-019")]
    [InlineData("result.Add(new OrderCancelled());", "STAGE-ESM-019")]
    [InlineData("return new OrderStarted();", "STAGE-ESM-019")]
    [InlineData("result.Add(context.Identity);", "STAGE-ESM-015")]
    public void should_refuse_a_body_that_cannot_use_the_typed_contract(string body, string code)
    {
        var plan = handler_model.Plan(handler_model.PossibleRequest(body));
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == code && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);
        Assert.Empty(plan.Artifacts);
    }

    [Fact]
    void should_refuse_a_descriptor_with_different_event_entries()
    {
        var request = handler_model.PossibleRequest();
        var descriptor = request.TypedContextDescriptors.Single();
        var result = descriptor.Result!;
        var plan = handler_model.Plan(request with { TypedContextDescriptors = [descriptor with { Result = result with { Entries = [.. result.Entries.Reverse()] } }] });
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-021");
        Assert.Empty(plan.Artifacts);
    }

    [Theory]
    [InlineData(false, 2u)]
    [InlineData(true, 1u)]
    public void should_refuse_a_requirement_for_a_different_result_version(bool possible, uint version)
    {
        var request = possible ? handler_model.PossibleRequest() : handler_model.Request();
        var requirement = request.ImplementationRequirements.Single() with { ResultVersion = version };
        var plan = handler_model.Plan(request with { ImplementationRequirements = [requirement] });
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-019");
        Assert.Empty(plan.Artifacts);
    }
}
#endif
