// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Semantics;

internal static class SemanticCallers
{
    internal static SemanticCaller From(ClaimsPrincipal principal, bool resolveQueryIdentity = false) => new(
        principal.Identity?.IsAuthenticated == true,
        [.. principal.FindAll(ClaimTypes.Role).Select(claim => claim.Value)],
        [.. principal.Claims.Where(claim => claim.Type != ClaimTypes.Role).Select(claim => new SemanticCallerClaim(claim.Type, claim.Value))])
    {
        Id = resolveQueryIdentity ? CallerId(principal) : null,
        UserName = resolveQueryIdentity ? UserName(principal) : null
    };

    static string? UserName(ClaimsPrincipal principal) =>
        principal.Identity?.Name is { Length: > 0 } name ? name : principal.FindFirst("preferred_username")?.Value;

    static string? CallerId(ClaimsPrincipal principal)
    {
        foreach (var type in new[] { "urn:cratis:identity:subject", ClaimTypes.NameIdentifier, "sub" })
        {
            var values = principal.FindAll(type).Where(claim => claim.Type == type && claim.Value.Length > 0)
                .Select(claim => claim.Value).Distinct(StringComparer.Ordinal).Take(2).ToArray();
            if (values.Length != 0) return values.Length == 1 ? values[0] : null;
        }

        return null;
    }
}
