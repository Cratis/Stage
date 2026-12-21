// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_body_carrying_command_handlers;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_containing_errors_at_the_nearest_owner;

public class with_an_inline_integrity_error : Specification
{
    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = handler_model.Plan(handler_model.Request("} public class Escaped {", retainIdentities: true));

    [Fact] void should_keep_the_inline_refusal_as_an_error() => _plan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "STAGE-INLINE-INTEGRITY" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);
    [Fact] void should_retain_an_inventory_of_the_owners() => _plan.Inventory!.Constructs.IsEmpty.ShouldBeFalse();
    [Fact] void should_carry_no_owner_evidence_for_it() => _plan.Inventory!.Constructs.SelectMany(construct => construct.RefusalReasons).ShouldNotContain(reason => reason.Code == "STAGE-INLINE-INTEGRITY");
}
