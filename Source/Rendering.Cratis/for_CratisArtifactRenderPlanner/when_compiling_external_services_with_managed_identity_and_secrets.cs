// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

/// <summary>
/// Builds, with warnings as errors, a generated application whose external services use managed identity, stored secrets and
/// stated idempotency, so the declarations and the secret provisioning compile against the pinned Chronicle client.
/// </summary>
public class when_compiling_external_services_with_managed_identity_and_secrets : a_generated_application
{
    protected override ArtifactRenderPlan CreatePlan() =>
        a_model_with_external_service_sinks.Plan(a_model_with_external_service_sinks.Compile(with_managed_identity_and_stored_secrets.Services + a_model_with_external_service_sinks.Source));

    string Declarations => ReadGeneratedFile(GeneratedFiles("Registration.cs").Single(path => ReadGeneratedFile(path).Contains(".WithManagedIdentity(")));

    [Fact] void should_declare_the_secret_header() => Declarations.ShouldContain(".WithSecretHeader(\"X-Api-Key\", \"customers-api-key\")");
    [Fact] void should_declare_the_secret_value() => Declarations.ShouldContain(".WithSecretValue(\"signature\", \"customer-{key}-signature\")");
    [Fact] void should_provision_the_secrets_before_registering() => Declarations.ShouldContain("eventStore.Secrets.Set(name, value)");

    [Fact]
    async Task should_build_without_warnings_against_the_pinned_client()
    {
        var build = await Run("external-services-secrets-debug.log", "build", "-c", "Debug", "-warnaserror");
        BuildWarnings(build).ShouldEqual(string.Empty);
    }
}
#endif
