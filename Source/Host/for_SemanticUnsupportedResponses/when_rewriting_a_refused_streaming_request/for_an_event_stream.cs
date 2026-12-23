// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticUnsupportedResponses.when_rewriting_a_refused_streaming_request;

public class for_an_event_stream : given.a_refused_request
{
    void Establish() => _context.Request.Headers.Accept = "text/event-stream";

    async Task Because() => await Rewrite();

    [Fact] void should_return_501() => _context.Response.StatusCode.ShouldEqual(StatusCodes.Status501NotImplemented);
    [Fact] void should_name_the_reason() => _body.ShouldContain("Unsupported(World) projects");
    [Fact] void should_not_leak_the_redacted_error() => _body.ShouldNotContain("An internal error occurred.");
}
