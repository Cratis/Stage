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

public class with_a_grpc_operation_without_a_key_field : Specification
{
    ArtifactRenderPlan _plan = null!;

    void Because()
    {
        var services = a_model_with_external_service_sinks.Services.Replace("    key balanceId\n    body balance", "    body balance", StringComparison.Ordinal);
        _plan = a_model_with_external_service_sinks.Plan(a_model_with_external_service_sinks.Compile(services + a_model_with_external_service_sinks.Source));
    }

    [Fact] void should_refuse_it_because_chronicle_needs_the_key_field() => _plan.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldContain(SemanticCratisAdmission.ExternalServiceOperationWithoutKey);
    [Fact] void should_render_nothing() => _plan.Artifacts.ShouldBeEmpty();
}
#endif
