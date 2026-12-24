// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Neo4j;

namespace Cratis.Stage.Host;

/// <summary>
/// Represents an <see cref="IGraphNamespaceResolver"/> that always answers the namespace the host stores its events in.
/// </summary>
/// <remarks>
/// A Stage host has one scope. Graph queries read the same namespace as every other query in the host.
/// </remarks>
internal sealed class HostGraphNamespaceResolver : IGraphNamespaceResolver
{
    /// <inheritdoc/>
    public string Resolve() => GraphDatabaseName.DefaultNamespace;
}
