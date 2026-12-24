// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Tenancy;
using Cratis.DependencyInjection;

namespace Cratis.Stage.Host;

/// <summary>
/// Represents an <see cref="ITenantIdResolver"/> that always answers the default tenant.
/// </summary>
/// <remarks>
/// A published host has one scope, so nothing in a request or in the configuration selects another one.
/// </remarks>
[IgnoreConvention]
internal sealed class HostTenantIdResolver : ITenantIdResolver
{
    /// <inheritdoc/>
    public string Resolve() => TenantId.Default.Value;
}
