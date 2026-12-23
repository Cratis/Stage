// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.AspNetCore.Http;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Answers queries the sandbox cannot run.
/// </summary>
internal static class SemanticUnsupportedQueries
{
    /// <summary>
    /// Marks the response of a request as unsupported and creates the exception that refuses it.
    /// </summary>
    /// <param name="artifact">The artifact that is not supported.</param>
    /// <param name="capability">The missing capability.</param>
    /// <param name="details">Why it is not supported.</param>
    /// <param name="http">The request, or null when there is no response left to mark.</param>
    /// <returns>The exception to throw.</returns>
    internal static SemanticQueryUnsupported Refuse(string artifact, string capability, string details, HttpContext? http)
    {
        if (http is { } context)
        {
            context.Items[SemanticRuntimeMarkers.Unsupported] = true;
            context.Items[SemanticRuntimeMarkers.UnsupportedMessage] = $"Unsupported({capability}) {artifact}: {details}";
            context.Response.Headers["Stage-Unsupported-Capability"] = capability;
            context.Response.Headers["Stage-Unsupported-Artifact"] = artifact;
        }

        return new SemanticQueryUnsupported(details);
    }
}
