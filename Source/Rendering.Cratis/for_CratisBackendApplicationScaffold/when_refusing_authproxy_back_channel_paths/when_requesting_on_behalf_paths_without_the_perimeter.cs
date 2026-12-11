// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisBackendApplicationScaffold.when_refusing_authproxy_back_channel_paths;

public class when_requesting_on_behalf_paths_without_the_perimeter : given.an_emitted_host_pipeline
{
    static readonly string[] _paths = ["/.cratis/on-behalf/grants", "/.cratis/on-behalf/sessions/started", "/.cratis/on-behalf/sessions/ended", "/.cratis/on-behalf/"];
    static readonly HttpMethod[] _methods = [HttpMethod.Get, HttpMethod.Head, HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete, HttpMethod.Options, HttpMethod.Patch];
    readonly List<(int Status, string Body, string? ContentType)> _results = [];

    async Task Because()
    {
        foreach (var method in _methods)
        {
            foreach (var path in _paths)
            {
                _results.Add(await Send(method, path));
            }
        }
    }

    [Fact] void should_answer_not_found_for_every_method_and_path() => _results.TrueForAll(result => result.Status == 404).ShouldBeTrue();
    [Fact] void should_answer_with_an_empty_body() => _results.TrueForAll(result => result.Body.Length == 0).ShouldBeTrue();
    [Fact] void should_never_answer_with_html() => _results.TrueForAll(result => result.ContentType != "text/html").ShouldBeTrue();
}
