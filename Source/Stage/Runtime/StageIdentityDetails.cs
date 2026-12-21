// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Runtime;

/// <summary>
/// The identity details resolved for a single command.
/// </summary>
/// <param name="Values">The identity values keyed by modeled path, retaining the provider's lookup behavior.</param>
public sealed record StageIdentityDetails(IReadOnlyDictionary<string, string> Values)
{
    /// <summary>
    /// Gets the caller's identifier, if available.
    /// </summary>
    public string? Id => Values.GetValueOrDefault("id");

    /// <summary>
    /// Gets the caller's display name, if available.
    /// </summary>
    public string? Name => Values.GetValueOrDefault("name");

    /// <summary>
    /// Gets the caller's user name, if available.
    /// </summary>
    public string? UserName => Values.GetValueOrDefault("userName");

    /// <summary>
    /// Gets the caller's subject, if available.
    /// </summary>
    public string? Subject => Values.GetValueOrDefault("subject");
}
