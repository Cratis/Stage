// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Specifications;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Host.for_SemanticUnsupportedResponses.given;

public class a_refused_request : Specification
{
    protected DefaultHttpContext _context = null!;
    protected string _body = string.Empty;

    void Establish()
    {
        _context = new();
        _context.Request.Path = "/api/projects/live";
        _context.Response.Body = new MemoryStream();
    }

    protected async Task Rewrite()
    {
        // Arc performs the query before it starts a stream or accepts a websocket, and writes a refusal as plain JSON.
        await SemanticUnsupportedResponses.Rewrite(_context, async () =>
        {
            _context.Items[SemanticRuntimeMarkers.UnsupportedMessage] = "Unsupported(World) projects: The world could not be read.";
            _context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await _context.Response.WriteAsync("""{"exceptionMessages":["An internal error occurred."]}""");
        });
        _context.Response.Body.Position = 0;
        _body = await new StreamReader(_context.Response.Body, Encoding.UTF8).ReadToEndAsync();
    }
}
