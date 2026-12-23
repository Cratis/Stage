// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_refusing_datetime_query_filters : Specification
{
    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = invoice_model.Plan(invoice_model.Compile(a_query_filter_model.Source.Replace("status String", "status DateTime", StringComparison.Ordinal)));

    [Fact]
    void should_not_publish_lossy_text_to_instant_equality_as_a_working_filter()
    {
        Assert.Equal(ArtifactRenderOutcome.Degraded, _plan.Outcome);
        Assert.Contains(_plan.Degradations, item => item.Diagnostic.Code == "STAGE-DEGRADE-002" &&
            item.Diagnostic.Message.Contains("STAGE-ESM-010", StringComparison.Ordinal) && item.Diagnostic.Message.Contains("status", StringComparison.Ordinal));
    }
}
