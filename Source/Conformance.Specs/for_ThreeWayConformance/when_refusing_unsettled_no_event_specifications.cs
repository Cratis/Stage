// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Conformance.Specs.for_ThreeWayConformance.given;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_ThreeWayConformance;

public class when_refusing_unsettled_no_event_specifications : Specification
{
    [Theory]
    [InlineData("no-observer", "no-observer")]
    [InlineData("fan-out", "fan-out")]
    [InlineData("cascade", "deeper reaction cascades")]
    [InlineData("command", "do not settle reactions")]
    [InlineData("loop", "feeds back into itself")]
    public void should_omit_the_unsettled_specification_without_refusing_the_application(string form, string reason)
    {
        var observed = form == "no-observer" ? "Finished" : "Started";
        var effect = form == "loop" ? "invokes Complete\n            id = id" : "produces Followed\n            for id\n            id = id";
        var extra = form switch
        {
            "fan-out" => """
                  reaction Sibling
                    when Started
                      produces Followed
                        for id
                        id = id
            """,
            "cascade" => """
                  reaction Finisher
                    when Followed
                      produces Finished
                        for id
                        id = id
            """,
            "loop" => """
                  reaction Repeater
                    when Followed
                      produces Followed
                        for id
                        id = id
            """,
            _ => ""
        };
        var action = form == "command" ? "when Begin\n          id = \"one\"" : "when append Started\n          for \"one\"\n          id = \"one\"";
        var model = a_recovery_plan.Compile($"""
            module Work
              feature Items
                slice Automation Recovery
                  command Begin
                    id String identifier
                    produces Started
                      for id
                      id = id
                  command Complete
                    id String identifier
                    produces Followed
                      for id
                      id = id
                  event Started
                    id String
                  event Followed
                    id String
                  event Finished
                    id String
                  reaction Worker
                    when {observed}
                      {effect}
            {extra}
                  specification NothingNew
                    {action}
                    then no events
            """);
        var plan = CratisRendering.Plan(model, SemanticExecutionPlan.Compile(model).Plan, new(ArtifactRenderScopeKind.Application, model.Application.Id), new("Recovery", "Recovery"));
        var specification = model.Application.Modules.Single().Features.Single().Slices.Single().Specifications.Single();
        plan.Success.ShouldBeTrue();
        plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Complete);
        plan.Refusals.Single().Artifact.ShouldEqual(specification.Id);
        plan.Artifacts.SelectMany(artifact => artifact.Sources).ShouldNotContain(specification.Id);
        plan.Diagnostics.Any(diagnostic => diagnostic.Code == "STAGE-ESM-011" && diagnostic.Message.Contains(reason, StringComparison.Ordinal)).ShouldBeTrue();
        plan.Diagnostics.Single(diagnostic => diagnostic.Code == "STAGE-ESM-011").Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Warning);
    }
}
#endif
