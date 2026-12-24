// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Tenancy;
using Cratis.Chronicle;
using Cratis.Specifications;
using Cratis.Stage.Host.for_OidcPublishedHost.given;
using Xunit;

namespace Cratis.Stage.Host.for_OidcPublishedHost;

public class when_a_tenant_is_configured : a_published_oidc_host
{
    TenantId _tenant = null!;
    EventStoreNamespaceName _namespace = null!;

    async Task Establish()
    {
        _values["Cratis:Arc:Tenancy:ResolverType"] = "Fixed";
        _values["Cratis:Arc:Tenancy:FixedTenantId"] = "other";
        await BuildHost();
    }

    void Because()
    {
        using var scope = _app.Services.CreateScope();
        _tenant = scope.ServiceProvider.GetRequiredService<ITenantIdAccessor>().Current;
        _namespace = scope.ServiceProvider.GetRequiredService<IEventStoreNamespaceResolver>().Resolve();
    }

    [Fact] void should_use_the_tenant_of_the_host() => _tenant.ShouldEqual(TenantId.Default);
    [Fact] void should_use_the_namespace_of_the_host() => _namespace.ShouldEqual(EventStoreNamespaceName.Default);
}
