// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Host;

internal static class SemanticUnsupportedResponses
{
    internal static async Task Rewrite(HttpContext context, Func<Task> next)
    {
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next();
            return;
        }

        var original = context.Response.Body;

        // A stream is written for as long as the client stays connected, so its frames pass straight through. Arc
        // writes a refusal before it starts a stream or accepts a websocket, so the first write tells them apart.
        await using var body = new SemanticResponseBody(original, () => !IsStreaming(context.Request) || IsUnsupported(context));
        context.Response.Body = body;
        try
        {
            await next();
            context.Response.Body = original;
            if (!body.IsHeld)
            {
                return;
            }

            var buffer = body.Held;
            buffer.Position = 0;
            if (IsUnsupported(context))
            {
                var message = (string)context.Items[SemanticRuntimeMarkers.UnsupportedMessage]!;
                var result = await JsonNode.ParseAsync(buffer) as JsonObject ?? throw new UnsupportedSemanticResponse();

                var messages = result.Select(property => property.Key).FirstOrDefault(key => key.Equals("exceptionMessages", StringComparison.OrdinalIgnoreCase)) ?? "exceptionMessages";
                result[messages] = JsonSerializer.SerializeToNode(new[] { message });
                var bytes = JsonSerializer.SerializeToUtf8Bytes(result);
                context.Response.StatusCode = StatusCodes.Status501NotImplemented;
                context.Response.ContentLength = bytes.Length;
                await original.WriteAsync(bytes, context.RequestAborted);
                return;
            }

            await buffer.CopyToAsync(original, context.RequestAborted);
        }
        finally
        {
            context.Response.Body = original;
        }
    }

    static bool IsUnsupported(HttpContext context) =>
        context.Response.StatusCode == StatusCodes.Status500InternalServerError &&
        context.Items[SemanticRuntimeMarkers.UnsupportedMessage] is string;

    static bool IsStreaming(HttpRequest request) =>
        request.Headers.Accept.Any(value => value?.Contains("text/event-stream", StringComparison.OrdinalIgnoreCase) == true) ||
        request.Headers.Upgrade.Any(value => value?.Contains("websocket", StringComparison.OrdinalIgnoreCase) == true);
}

internal sealed class UnsupportedSemanticResponse() : Exception("The Arc response for an unsupported semantic operation is not JSON.");
