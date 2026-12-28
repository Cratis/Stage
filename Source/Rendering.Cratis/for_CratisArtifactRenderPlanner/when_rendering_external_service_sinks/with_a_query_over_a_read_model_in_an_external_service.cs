// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks.given;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks;

public class with_a_query_over_a_read_model_in_an_external_service : Specification
{
    ArtifactRenderPlan _plan = null!;

    void Because()
    {
        var source = a_model_with_external_service_sinks.Source.Replace(
            "      projection BuildListing => Listing",
            "      query EveryListing => Listing[]\n      projection BuildListing => Listing",
            StringComparison.Ordinal);
        _plan = a_model_with_external_service_sinks.Plan(a_model_with_external_service_sinks.Compile(a_model_with_external_service_sinks.Services + source));
    }

    [Fact] void should_refuse_a_list_because_the_service_can_only_read_one_instance_by_key() => _plan.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldContain(SemanticCratisAdmission.QueryOverExternalSink);
    [Fact] void should_render_nothing() => _plan.Artifacts.ShouldBeEmpty();
}
#endif
