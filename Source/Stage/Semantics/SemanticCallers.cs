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

    static string? UserName(ClaimsPrincipal principal)
    {
        string[] names = [.. AuthenticatedIdentities(principal).SelectMany(identity => Values(identity, identity.NameClaimType)).Distinct(StringComparer.Ordinal)];
        return Single(names.Length != 0 ? names : Values(principal, "preferred_username"));
    }

    // The first claim type present decides, as in a rendered application; a disagreement never falls through to the next one.
    static string? CallerId(ClaimsPrincipal principal) =>
        Single(_identifierClaims.Select(type => Values(principal, type)).FirstOrDefault(candidates => candidates.Length != 0) ?? []);

    static string? Single(string[] values) => values is [var value] && !string.IsNullOrWhiteSpace(value) ? value : null;

    // Nothing has vouched for the claims of an identity that is not authenticated, even next to one that is.
    static IEnumerable<ClaimsIdentity> AuthenticatedIdentities(ClaimsPrincipal principal) => principal.Identities.Where(identity => identity.IsAuthenticated);

    static string[] Values(ClaimsPrincipal principal, string type) =>
        [.. AuthenticatedIdentities(principal).SelectMany(identity => Values(identity, type)).Distinct(StringComparer.Ordinal)];

    static IEnumerable<string> Values(ClaimsIdentity identity, string type) =>
        identity.FindAll(type).Where(claim => claim.Type == type && claim.Value.Length > 0).Select(claim => claim.Value);
}
