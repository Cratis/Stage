// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Security.Principal;
using Cratis.Arc.Commands;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Api;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Microsoft.AspNetCore.Http;

namespace Cratis.Stage.Semantics;

internal static class SemanticCommandAccess
{
    const string OccurrenceKey = "Stage.Semantic.Occurrence";

    internal static SemanticCommandOccurrence Occurrence(CommandContext context, ClaimsPrincipal principal)
    {
        if (context.Values.TryGetValue(OccurrenceKey, out var stored) && stored is SemanticCommandOccurrence occurrence)
        {
            return occurrence;
        }

        occurrence = new(
            context.ReceivedAt != default ? context.ReceivedAt : DateTimeOffset.UtcNow,
            CallerValue(principal, SemanticEventContextValueKind.CausedBySubject),
            CallerValue(principal, SemanticEventContextValueKind.CausedByName),
            CallerValue(principal, SemanticEventContextValueKind.CausedByUserName));
        context.Values[OccurrenceKey] = occurrence;
        return occurrence;
    }

    /// <summary>
    /// Finds a caller identity member that the command records and that the principal has several values for.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="principal">The principal of the request.</param>
    /// <returns>The name of the member, or null when the principal has at most one value for each.</returns>
    internal static string? AmbiguousMember(SemanticCommand command, ClaimsPrincipal principal) => command.Produces
        .SelectMany(produced => produced.Mappings)
        .Where(mapping => SemanticIdentityDetailSupport.IsCausedBy(mapping.Source))
        .Select(mapping => ((SemanticEventContextExpression)mapping.Source).Value)
        .Where(kind => CallerValues(principal, kind).Length > 1)
        .Select(SemanticIdentityDetailSupport.MemberName)
        .FirstOrDefault();

    internal static ClaimsPrincipal Principal(IHttpContextAccessor accessor) => accessor.HttpContext?.User ?? new ClaimsPrincipal();

    internal static IReadOnlyDictionary<string, System.Text.Json.JsonElement> Payload(CommandContext context) =>
        context.Command is DynamicCommand command ? command.Data.AsReadOnly() : new Dictionary<string, System.Text.Json.JsonElement>();

    static string CallerValue(ClaimsPrincipal principal, SemanticEventContextValueKind kind) =>
        CallerValues(principal, kind) is [var value] ? value : string.Empty;

    // A rendered application reads the same claims in CommandIdentityDetails. Keep the two equal.
    static string[] CallerValues(ClaimsPrincipal principal, SemanticEventContextValueKind kind)
    {
        if (principal.Identity?.IsAuthenticated != true) return [];

        return kind switch
        {
            SemanticEventContextValueKind.CausedBySubject => Claims(principal, "sub") is { Length: > 0 } subjects ? subjects : Claims(principal, ClaimTypes.NameIdentifier),
            SemanticEventContextValueKind.CausedByName => Claims(principal, ClaimTypes.Name),
            _ => UserNames(principal.Identity)
        };
    }

    static string[] UserNames(IIdentity identity)
    {
        if (identity is ClaimsIdentity claims && claims.FindAll(claims.NameClaimType).Select(claim => claim.Value).Distinct(StringComparer.Ordinal).ToArray() is { Length: > 1 } several)
        {
            return several;
        }

        return identity.Name is { } name ? [name] : [];
    }

    // Nothing has vouched for the claims of an identity that is not authenticated, even next to one that is.
    static string[] Claims(ClaimsPrincipal principal, string type) =>
    [
        .. principal.Identities.Where(identity => identity.IsAuthenticated)
            .SelectMany(identity => identity.FindAll(type))
            .Select(claim => claim.Value)
            .Distinct(StringComparer.Ordinal)
    ];
}
