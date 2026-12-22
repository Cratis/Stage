// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

/// <summary>
/// The recovery corpus (v17): a redelivered approval invokes a claim whose fact sets off a finishing reaction, and a filtered redelivery
/// invokes nothing. The generated application runs the invoked command for real and drives the cascade until it settles, so both
/// redelivery specifications pass with the outcomes of the reference executor.
/// </summary>
public class when_executing_settled_redeliveries : a_generated_application
{
    const string Source = """
        concept PaymentId : String
        module Billing
          feature Payments
            slice Automation Recovery
              event Approved
                id PaymentId
              event Claimed
                id PaymentId
              event Finished
                id PaymentId
              event OtherObserved
                id PaymentId
              command Claim
                id PaymentId identifier
                produces Claimed
                  for id
                  id = id
              reaction Claimer
                when Approved
                  id
                  invokes Claim
                    id = id
                where id == "payment-a"
              reaction Other
                when Approved
                  id
                  produces OtherObserved
                    id = id
              reaction Finisher
                when Claimed
                  id
                  produces Finished
                    id = id
              specification RedeliveryCascade
                given Approved
                  id = "payment-a"
                when redelivered Approved to Claimer
                then Claimed
                  id = "payment-a"
                then Finished
                  id = "payment-a"
              specification FilteredRedelivery
                given Approved
                  id = "ignored"
                when redelivered Approved to Claimer
                then no events
        """;

    protected override ArtifactRenderPlan CreatePlan() => when_rendering_a_pure_reducer.Plan(when_rendering_a_pure_reducer.Load(Source).GetAwaiter().GetResult());

    [Fact]
    async Task should_settle_the_invoked_command_and_its_cascade()
    {
        try
        {
            Assert.Single(GeneratedFiles("when_redelivery_cascade.cs"));
            Assert.Single(GeneratedFiles("when_filtered_redelivery.cs"));
            var build = await Run("settled-redeliveries-build.log", "build", "Projects.csproj", "-c", "Debug", "-warnaserror", "--nologo");
            Assert.Equal(string.Empty, BuildWarnings(build));
            var results = await Run("settled-redeliveries-test.log", "test", "Projects.csproj", "-c", "Debug", "--no-build", "--no-restore", "--nologo");
            Assert.Contains("Passed!", results, StringComparison.Ordinal);
            Assert.DoesNotContain("Failed!", results, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup();
        }
    }
}
#endif
