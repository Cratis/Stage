// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Policies.for_StatePolicies;

// Arc narrows a list once and refuses a live result, so the application would answer every call to such a query with an error.
public class when_an_observable_query_narrows_its_rows
{
    [Theory]
    [InlineData("vessel.approved == true")]
    [InlineData("vessel.owner == $identity.id")]
    [InlineData("vessel.owner == $identity.userName")]
    [InlineData("authenticated and vessel.approved == true")]
    public void should_refuse_the_query_and_still_render_it_as_a_snapshot(string condition)
    {
        var observable = opaque_policy_model.Plan(Source(condition, "observable "));
        observable.Success.ShouldBeFalse();
        Assert.Contains(observable.Diagnostics, diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Code == "STAGE-ESM-016");

        var snapshot = opaque_policy_model.Plan(Source(condition, string.Empty));
        Assert.True(snapshot.Success, opaque_policy_model.Errors(snapshot));
    }

    [Fact]
    public void should_refuse_the_query_in_a_state_change_slice()
    {
        var source = Source("vessel.approved == true", "observable ").Replace("slice StateView VesselList", "slice StateChange RegisterVessel", StringComparison.Ordinal);
        var plan = opaque_policy_model.Plan(source);
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Code == "STAGE-ESM-016");
    }

    static string Source(string condition, string delivery) => $$"""
        concept VesselId : String
        policy MayList
          reads Vessel as vessel by vesselId
          require {{condition}}
        module Fleet
          feature Vessels
            slice StateView VesselList
              readmodel Vessel
                vesselId VesselId key
                owner String
                approved Bool
              event VesselRegistered
                owner String
                approved Bool
              projection BuildVessel => Vessel
                from VesselRegistered
                  vesselId = $eventSourceId
                  owner = owner
                  approved = approved
              query Vessels => {{delivery}}Vessel[]
                narrow MayList
        """;
}
#endif
