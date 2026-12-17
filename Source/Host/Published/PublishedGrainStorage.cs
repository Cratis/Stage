// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Host.Published;

/// <summary>
/// The MongoDB target for grain state in a published Stage silo.
/// </summary>
/// <param name="ConnectionString">The connection string used by the silo.</param>
/// <param name="DatabaseName">The database that holds the grain state.</param>
internal sealed record PublishedGrainStorage(string ConnectionString, string DatabaseName)
{
    /// <inheritdoc/>
    public override string ToString() => DatabaseName;
}
