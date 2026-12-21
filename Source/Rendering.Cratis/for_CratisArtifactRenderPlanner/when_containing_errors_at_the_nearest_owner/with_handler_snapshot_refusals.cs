// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_body_carrying_command_handlers;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_containing_errors_at_the_nearest_owner;

public class with_handler_snapshot_refusals : Specification
{
    const string CompositeSource = """
        type ShippingAddress
          street String
        module Orders
          feature Ordering
            slice StateChange Place
              command PlaceOrder
                orderId Uuid identifier
                name String
                address ShippingAddress
                handler
                  implementation
                    hint "Normalize the name"
                produces event OrderPlaced
                  name String = name
        """;

    // A composite snapshot is a handler shape; reading the caller's identity is an authorization refusal and stays plan-wide.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    void should_record_only_a_shape_refusal_once_on_the_command(bool shape, int evidence)
    {
        var request = shape
            ? handler_model.Request(source: CompositeSource, retainIdentities: true)
            : handler_model.Request("return new OrderPlaced(context.Identity.Id);", retainIdentities: true);
        var command = request.Model.Application.Modules.Single().Features.Single().Slices.Single().Commands.Single().Id;

        var plan = handler_model.Plan(request);

        plan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "STAGE-ESM-015" && diagnostic.Artifact == command);
        SemanticId[] reasons = [.. plan.Inventory!.Constructs.SelectMany(construct => construct.RefusalReasons.Where(reason => reason.Code == "STAGE-ESM-015").Select(_ => construct.Identity))];
        (reasons.Length, reasons.All(owner => owner == command)).ShouldEqual((evidence, true));
    }
}
