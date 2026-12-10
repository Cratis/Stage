// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisBackendApplicationScaffold.when_refusing_authproxy_back_channel_paths;

public class when_requesting_on_behalf_paths_behind_the_perimeter : given.an_emitted_host_pipeline
{
    static readonly HttpMethod[] _methods = [HttpMethod.Get, HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete];
    readonly List<(int Status, string Body, string? ContentType)> _signedIn = [];
    readonly List<(int Status, string Body, string? ContentType)> _signedOut = [];

    protected override bool WithPerimeter => true;

    async Task Because()
    {
        foreach (var method in _methods)
        {
            _signedIn.Add(await Send(method, "/.cratis/on-behalf/grants", signedIn: true));
            _signedOut.Add(await Send(method, "/.cratis/on-behalf/grants"));
        }
    }

    [Fact] void should_answer_not_found_with_an_empty_body_for_a_session() => _signedIn.TrueForAll(result => result.Status == 404 && result.Body.Length == 0).ShouldBeTrue();
    [Fact] void should_never_answer_a_session_with_html() => _signedIn.TrueForAll(result => result.ContentType != "text/html").ShouldBeTrue();
    [Fact] void should_never_succeed_without_a_session() => _signedOut.TrueForAll(result => result.Status >= 300 && result.ContentType != "text/html").ShouldBeTrue();
}
