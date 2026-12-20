// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Runtime;

/// <summary>
/// Defines the system that resolves the identity behind the current command asynchronously, once per request.
/// </summary>
/// <remarks>
/// An <see cref="IProvideStageIdentity"/> that also implements this interface is resolved through it; other providers
/// keep being read through <see cref="IProvideStageIdentity.Current"/>.
/// </remarks>
public interface IResolveStageIdentity
{
    /// <summary>
    /// Resolves the caller's identity for the current command without sharing it across requests.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token for the command execution.</param>
    /// <returns>The resolved identity details; empty when there is no authenticated caller.</returns>
    /// <exception cref="OperationCanceledException">The command execution was canceled.</exception>
    ValueTask<StageIdentityDetails> Resolve(CancellationToken cancellationToken);
}
