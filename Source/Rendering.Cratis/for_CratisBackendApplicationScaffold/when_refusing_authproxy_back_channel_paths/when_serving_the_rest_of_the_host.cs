// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisBackendApplicationScaffold.when_refusing_authproxy_back_channel_paths;

public class when_serving_the_rest_of_the_host : given.an_emitted_host_pipeline
{
    (int Status, string Body, string? ContentType) _root;
    (int Status, string Body, string? ContentType) _route;
    (int Status, string Body, string? ContentType) _lookalike;
    (int Status, string Body, string? ContentType) _health;

    async Task Because()
    {
        _root = await Send(HttpMethod.Get, "/");
        _route = await Send(HttpMethod.Get, "/loans/42");
        _lookalike = await Send(HttpMethod.Get, "/.cratis/on-behalf-notes");
        _health = await Send(HttpMethod.Get, "/healthz");
    }

    [Fact] void should_serve_the_index_for_the_root() => _root.Body.ShouldContain(given.an_emitted_host_pipeline.IndexMarker);
    [Fact] void should_serve_the_index_for_an_application_route() => _route.Body.ShouldContain(given.an_emitted_host_pipeline.IndexMarker);
    [Fact] void should_serve_the_index_for_a_path_that_only_looks_like_the_prefix() => _lookalike.Body.ShouldContain(given.an_emitted_host_pipeline.IndexMarker);
    [Fact] void should_keep_answering_health() => (_health.Status, _health.Body).ShouldEqual((200, "Healthy"));
}
