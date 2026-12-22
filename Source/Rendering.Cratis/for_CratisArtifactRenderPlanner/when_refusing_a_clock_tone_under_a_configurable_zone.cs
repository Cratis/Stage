// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_refusing_a_clock_tone_under_a_configurable_zone : Specification
{
    ArtifactRenderPlan _configurable = null!;

    void Because()
    {
        _configurable = invoice_model.Plan(invoice_model.Compile(a_query_tone_model.Source.Replace("time zone \"Europe/Oslo\"", "time zone configurable default \"Europe/Oslo\"", StringComparison.Ordinal)));
    }

    [Fact]
    void should_not_publish_clock_tones_as_if_the_zone_were_fixed()
    {
        Assert.Equal(ArtifactRenderOutcome.Degraded, _configurable.Outcome);
        Assert.Equal(2, _configurable.Degradations.Count(item => item.Diagnostic.Code == "STAGE-DEGRADE-002" && item.Diagnostic.Message.Contains("STAGE-ESM-016", StringComparison.Ordinal)));
    }
}
