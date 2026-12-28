// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks.given;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_named_sinks.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks;

public class when_the_model_changes_a_service : Specification
{
    const string Original = a_model_with_external_service_sinks.Services;

    SemanticCompilation _original = null!;
    string _originalDigest = null!;

    void Establish()
    {
        _original = a_model_with_external_service_sinks.Compile(Original + a_model_with_external_service_sinks.Source);
        _originalDigest = a_model_with_named_sinks.InputDigest(a_model_with_named_sinks.Profile(_original));
    }

    string DigestOf(string services) => a_model_with_named_sinks.InputDigest(a_model_with_named_sinks.Profile(a_model_with_external_service_sinks.Compile(services + a_model_with_external_service_sinks.Source)));

    [Fact] void should_not_move_the_model_revision_for_a_route() => a_model_with_external_service_sinks.Compile(Original.Replace("/customers/{key}\n    header", "/clients/{key}\n    header", StringComparison.Ordinal) + a_model_with_external_service_sinks.Source).Model.Revision.ShouldEqual(_original.Model.Revision);
    [Fact] void should_change_the_render_hash_for_a_route() => DigestOf(Original.Replace("PUT    /customers/{key}", "PUT    /clients/{key}", StringComparison.Ordinal)).ShouldNotEqual(_originalDigest);
    [Fact] void should_change_the_render_hash_for_a_header() => DigestOf(Original.Replace("\"acme\"", "\"other\"", StringComparison.Ordinal)).ShouldNotEqual(_originalDigest);
    [Fact] void should_change_the_render_hash_for_the_replay_mode() => DigestOf(Original.Replace("replay none", "replay allowed", StringComparison.Ordinal)).ShouldNotEqual(_originalDigest);
    [Fact] void should_change_the_render_hash_for_a_key_field() => DigestOf(Original.Replace("key balanceId\n    body", "key id\n    body", StringComparison.Ordinal)).ShouldNotEqual(_originalDigest);
    [Fact] void should_change_the_render_hash_when_the_remove_operation_is_dropped() => DigestOf(Original.Replace("    remove DeleteCustomer\n", string.Empty, StringComparison.Ordinal)).ShouldNotEqual(_originalDigest);
    [Fact] void should_keep_the_render_hash_when_nothing_changes() => DigestOf(Original).ShouldEqual(_originalDigest);
}
#endif
