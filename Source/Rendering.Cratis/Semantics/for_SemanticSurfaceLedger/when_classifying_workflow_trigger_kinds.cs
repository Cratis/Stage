// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSurfaceLedger;

public class when_classifying_workflow_trigger_kinds : Specification
{
    [Theory]
    [InlineData("SemanticWorkflowTriggerKind.Event")]
    [InlineData("SemanticWorkflowTriggerKind.StateEntered")]
    [InlineData("SemanticWorkflowTriggerKind.Manual")]
    void should_render_the_trigger_kinds_the_host_starts_runs_on(string member) =>
        SemanticSurfaceLedger.Entries[member].ShouldEqual(new(SemanticSurfaceDispositionKind.Rendered));

    [Fact]
    void should_keep_schedule_triggers_refused() =>
        SemanticSurfaceLedger.Entries["SemanticWorkflowTriggerKind.Schedule"].ShouldEqual(new(SemanticSurfaceDispositionKind.Rejected, "STAGE-LIFECYCLE-007"));
}
