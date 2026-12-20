// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Cratis.Stage.Runtime;

/// <summary>
/// Resolves the identity behind the current command from the authenticated caller on the HTTP request.
/// </summary>
/// <param name="httpContextAccessor">The accessor for the current HTTP context.</param>
public sealed class StageIdentity(IHttpContextAccessor httpContextAccessor) : IProvideStageIdentity, IResolveStageIdentity
{
    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string> Current() => ResolveClaims();

    /// <inheritdoc/>
    public ValueTask<StageIdentityDetails> Resolve(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(new StageIdentityDetails(ResolveClaims().AsReadOnly()));
    }

    static void Add(Dictionary<string, string> values, string key, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            values[key] = value;
        }
    }

    Dictionary<string, string> ResolveClaims()
    {
        if (httpContextAccessor.HttpContext?.User is not { Identity.IsAuthenticated: true } user)
        {
            return [];
        }

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Add(values, "id", user.FindFirstValue(ClaimTypes.NameIdentifier));
        Add(values, "name", user.FindFirstValue(ClaimTypes.Name) ?? user.Identity.Name);
        Add(values, "userName", user.Identity.Name);
        Add(values, "subject", user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier));

        return values;
    }
}
