// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_newer_semantic_constructs;

/// <summary>
/// The caller's identity is only captured into a required text or uuid property without an enumeration.
/// </summary>
public class with_an_unsupported_command_occurrence_mapping : Specification
{
    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = invoice_model.Plan(invoice_model.Compile("""
        concept ActorKind : String
          values
            staff

        module Directory
          feature Registration
            slice StateChange RecordCaller
              command Record
                id String identifier
                produces Recorded
                  for id
                  actor = $context.causedBy.name
              event Recorded
                actor ActorKind
        """));

    [Fact] void should_report_the_unsupported_context() => _plan.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldContain("STAGE-ESM-013");
    [Fact] void should_name_the_member() => Assert.Contains(_plan.Diagnostics, diagnostic => diagnostic.Message.Contains("$identity.name ($context.causedBy.name) in event property 'actor'", StringComparison.Ordinal));
    [Fact] void should_not_generate_artifacts() => _plan.Artifacts.ShouldBeEmpty();
}
