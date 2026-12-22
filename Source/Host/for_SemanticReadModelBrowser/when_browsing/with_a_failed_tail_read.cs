// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticReadModelBrowser.given;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticReadModelBrowser.when_browsing;

public class with_a_failed_tail_read : a_browser
{
    HttpStatusCode _failed;
    string _body = null!;
    HttpStatusCode _later;

    async Task Because()
    {
        var available = false;
        ((ISemanticFactTail)_facts).Tail().Returns(_ => available
            ? Task.FromResult(ulong.MaxValue)
            : Task.FromException<ulong>(new SemanticCommandExecutionFailed("Tail unavailable.")));
        using var failed = await _client.GetAsync($"{SemanticReadModelBrowser.Route}/{ModelId}");
        _failed = failed.StatusCode;
        _body = await failed.Content.ReadAsStringAsync();
        available = true;
        using var later = await _client.GetAsync($"{SemanticReadModelBrowser.Route}/{ModelId}");
        _later = later.StatusCode;
    }

    [Fact] void should_refuse_the_read() => _failed.ShouldEqual(HttpStatusCode.ServiceUnavailable);
    [Fact] void should_say_the_world_is_unavailable() => _body.ShouldContain("unavailable");
    [Fact] void should_serve_the_next_read() => _later.ShouldEqual(HttpStatusCode.OK);
}
