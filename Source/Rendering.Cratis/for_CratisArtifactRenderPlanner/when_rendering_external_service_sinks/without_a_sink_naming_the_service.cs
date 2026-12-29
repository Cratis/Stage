// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks;

public class without_a_sink_naming_the_service : Specification
{
    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = a_model_with_external_service_sinks.Plan(a_model_with_external_service_sinks.Compile(a_model_with_external_service_sinks.Services + a_model_with_external_service_sinks.WithoutChoices));

    [Fact] void should_render_successfully() => Assert.True(_plan.Success, string.Join("; ", _plan.Diagnostics));
    [Fact] void should_register_no_service_nothing_stores_to() => _plan.Artifacts.ShouldNotContain(artifact => artifact.RelativePath.EndsWith("GeneratedExternalServices/Registration.cs", StringComparison.Ordinal));
    [Fact] void should_store_the_read_model_in_the_default_sink() => a_model_with_external_service_sinks.Text(_plan, "Directory.cs").ShouldNotContain("ExternalServiceSink");
}
#endif
