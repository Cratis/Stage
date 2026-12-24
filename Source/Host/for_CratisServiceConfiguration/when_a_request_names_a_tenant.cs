// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Tenancy;
using Cratis.Chronicle;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_CratisServiceConfiguration;

public class when_a_request_names_a_tenant : Specification
{
    ServiceProvider _services = null!;
    IServiceScope _scope = null!;
    EventStoreNamespaceName _namespace = null!;

    void Establish()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddStageCratis("Scope", "Stage");
        builder.Services.AddSingleton<ITenantIdAccessor>(new NamedTenant());
        _services = builder.Services.BuildServiceProvider();
        _scope = _services.CreateScope();
    }

    void Because() => _namespace = _scope.ServiceProvider.GetRequiredService<IEventStoreNamespaceResolver>().Resolve();

    [Fact] void should_use_the_namespace_of_the_host() => _namespace.ShouldEqual(EventStoreNamespaceName.Default);

    void Destroy()
    {
        _scope.Dispose();
        _services.Dispose();
    }

    sealed class NamedTenant : ITenantIdAccessor
    {
        public TenantId Current => "other";
    }
}
