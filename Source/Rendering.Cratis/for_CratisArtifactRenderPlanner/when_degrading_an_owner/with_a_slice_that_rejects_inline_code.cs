// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_body_carrying_command_handlers;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner;

public class with_a_slice_that_rejects_inline_code : Specification
{
    const string Source = """
        module Orders
          feature Ordering
            slice StateChange Place
              command PlaceOrder
                orderId Uuid identifier
                name String
                handler
                  implementation
                    hint "Normalize the name"
                produces event OrderPlaced
                  name String = name
            slice StateChange Cancel
              command CancelOrder
                orderId Uuid identifier
                name String
                handler
                  implementation
                    hint "Keep the name"
                produces event OrderCancelled
                  name String = name
        """;

    ArtifactRenderRequest _request = null!;
    ArtifactRenderPlan _plan = null!;

    void Establish()
    {
        // The PlaceOrder body escapes its containing member, which the structural containment proof refuses; CancelOrder is independent and healthy.
        _request = handler_model.Request(source: Source, bodies: new Dictionary<string, string>
        {
            ["PlaceOrder"] = "} public class Escaped {",
            ["CancelOrder"] = "return new OrderCancelled(context.Command.Name);"
        });
    }

    void Because() => _plan = new CratisArtifactRenderPlanner().Plan(_request);

    [Fact] void should_refuse_the_whole_render() => _plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Refused);
    [Fact] void should_keep_the_inline_refusal_as_an_error() => _plan.Diagnostics.Any(diagnostic => diagnostic.Code == "STAGE-INLINE-INTEGRITY" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error).ShouldBeTrue();
    [Fact] void should_not_publish_artifacts() => _plan.Artifacts.ShouldBeEmpty();
    [Fact] void should_not_degrade_any_owner() => _plan.Degradations.ShouldBeEmpty();
}
