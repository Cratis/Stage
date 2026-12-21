// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_containing_errors_at_the_nearest_owner;

public class with_production_refusals : an_unsupported_event_request
{
    // A duplicate tag is a production shape; missing payload mappings change what the event carries, so they stay plan-wide.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    void should_record_only_a_shape_refusal_once_on_the_command(bool shape, int evidence)
    {
        SemanticId command = default;
        ChangeIndependent(slice =>
        {
            var owner = slice.Commands[0];
            command = owner.Id;
            var produced = owner.Produces[0];
            produced = shape ? produced with { Tags = ["billing", "billing"] } : produced with { Mappings = [] };
            return slice with { Commands = slice.Commands.SetItem(0, owner with { Produces = owner.Produces.SetItem(0, produced) }) };
        });

        var plan = _planner.Plan(_request);

        plan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "STAGE-ESM-006" && diagnostic.Artifact == command);
        SemanticId[] reasons = [.. plan.Inventory!.Constructs.SelectMany(construct => construct.RefusalReasons.Where(reason => reason.Code == "STAGE-ESM-006").Select(_ => construct.Identity))];
        (reasons.Length, reasons.All(owner => owner == command)).ShouldEqual((evidence, true));
    }
}
