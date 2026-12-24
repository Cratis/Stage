// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Describes the principal of a request to the semantic evaluator.
/// </summary>
internal static class SemanticCallers
{
    static readonly string[] _identifierClaims = ["urn:cratis:identity:subject", ClaimTypes.NameIdentifier, "sub"];

    /// <summary>
    /// Creates the caller policies and caller-sourced query keys are evaluated for. Only an authenticated principal has an identifier or a
    /// user name, and one that disagrees with itself has none, so whatever compares with it denies.
    /// </summary>
    /// <param name="principal">The principal of the request.</param>
    /// <returns>The caller.</returns>
    internal static SemanticCaller From(ClaimsPrincipal principal) => new(
        principal.Identity?.IsAuthenticated == true,
        [.. principal.FindAll(ClaimTypes.Role).Select(claim => claim.Value)],
        [.. principal.Claims.Where(claim => claim.Type != ClaimTypes.Role).Select(claim => new SemanticCallerClaim(claim.Type, claim.Value))])
    {
        Id = principal.Identity?.IsAuthenticated == true ? CallerId(principal) : null,
        UserName = principal.Identity?.IsAuthenticated == true ? UserName(principal) : null
    };

    static string? UserName(ClaimsPrincipal principal) => Agreed(
        principal,
        identity => Values(identity, identity.FindFirst(identity.NameClaimType) is null ? "preferred_username" : identity.NameClaimType));

    // The first claim type present decides, in the order a rendered application uses; a disagreement or a blank value never falls through to the next one.
    static string? CallerId(ClaimsPrincipal principal) => Agreed(
        principal,
        identity => _identifierClaims.FirstOrDefault(type => identity.FindFirst(type) is not null) is { } deciding ? Values(identity, deciding) : []);

    // Two authenticated identities that state different values name no caller. One that states none is ignored, so the other's value is
    // used. Nothing has vouched for the claims of an identity that is not authenticated, even next to one that is.
    static string? Agreed(ClaimsPrincipal principal, Func<ClaimsIdentity, IEnumerable<string>> values)
    {
        string[] candidates = [.. principal.Identities.Where(identity => identity.IsAuthenticated).SelectMany(values).Distinct(StringComparer.Ordinal)];
        return candidates is [var value] && !string.IsNullOrWhiteSpace(value) ? value : null;
    }

    // An identity finds its claims without regard to casing, so every spelling takes part in the decision.
    static IEnumerable<string> Values(ClaimsIdentity identity, string type) => identity.FindAll(type).Select(claim => claim.Value);
}
