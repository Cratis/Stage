// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_admitting_refusal_settled_reactions;

public class with_an_invoked_rule_reading_operation_context : Specification
{
    [Theory]
    [InlineData("return context.CausedBy.Subject == \"clerk-1\";")]
    [InlineData("return context.Tenant.Value != \"blocked\";")]
    void should_refuse_the_refusal_scenario(string body)
    {
        var (plan, specification) = Plan(body);

        plan.Refusals.ShouldContain(refusal => refusal.Artifact == specification && refusal.Codes.Contains("STAGE-ESM-011"));
    }

    [Fact]
    void should_admit_the_refusal_scenario_without_a_context_read()
    {
        var (plan, specification) = Plan("return id != \"blocked\";");

        plan.Refusals.ShouldNotContain(refusal => refusal.Artifact == specification);
    }

    static (ArtifactRenderPlan Plan, SemanticId Specification) Plan(string body)
    {
        var loaded = validation_body_model.Load(Source(body));
        var specification = loaded.Model.Application.Modules.Single().Features.Single().Slices
            .Single(slice => slice.Name == "FollowUp").Specifications.Single(candidate => candidate.Name == "Refused");
        return (opaque_policy_model.Plan(loaded), specification.Id);
    }

    // The reaction invokes Complete as the reactor; the caller the append specification states never reaches its rule.
    static string Source(string body) => $$"""
        module Work
          feature Processing
            slice Automation FollowUp
              command Start
                id String identifier
                produces Started
                  for id
                  id = id
              event Started
                id String
              reaction Worker
                runs as system
                when Started
                  invokes Complete
                    id = id
                    on refused
                      acknowledge
              specification Refused
                given caller
                  authenticated
                  claim "sub" = "clerk-1"
                when append Started
                  for "blocked"
                  id = "blocked"
                then no events
            slice StateChange Completion
              command Complete
                id String identifier
                validate
                  id rule ClerkOnly message "blocked"
                    ```csharp
                    {{body}}
                    ```
                produces Completed
                  for id
                  id = id
              event Completed
                id String
        """;
}
#endif
