// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactAppender.given;

/// <summary>
/// Marks a fact that requires the pinned Chronicle kernel.
/// </summary>
public sealed class PinnedKernelFactAttribute : FactAttribute
{
    /// <summary>
    /// Gets the configured Chronicle connection string.
    /// </summary>
    public static string Connection => Environment.GetEnvironmentVariable("STAGE_CHRONICLE_MONGO_CONNECTION") ?? string.Empty;

    /// <inheritdoc/>
    public override string? Skip
    {
        get => string.IsNullOrWhiteSpace(Connection)
            ? "STAGE_CHRONICLE_MONGO_CONNECTION is not configured."
            : null;
        set => base.Skip = value;
    }
}
