// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Neo4j;
using Cratis.Arc.Tenancy;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_CratisServiceConfiguration;

public class when_a_request_names_a_tenant_and_neo4j_is_configured : Specification
{
    const string EventStore = "GraphNamespace";
    ServiceProvider _services = null!;
    IServiceScope _scope = null!;
    string _namespace = null!;
    string _database = null!;

    void Establish()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Cratis:Neo4j:Server"] = "bolt://localhost:7687" });
        builder.AddStageCratis(EventStore, "Stage");
        builder.Services.AddSingleton<ITenantIdAccessor>(new NamedTenant());
        _services = builder.Services.BuildServiceProvider();
        _scope = _services.CreateScope();
    }

    void Because()
    {
        _namespace = _scope.ServiceProvider.GetRequiredService<IGraphNamespaceResolver>().Resolve();
        _database = _scope.ServiceProvider.GetRequiredService<IGraphDatabaseNameResolver>().Resolve();
    }

    [Fact] void should_use_the_namespace_of_the_host() => _namespace.ShouldEqual(GraphDatabaseName.DefaultNamespace);
    [Fact] void should_use_the_database_of_that_namespace() => _database.ShouldEqual(GraphDatabaseName.For(null, EventStore, GraphDatabaseName.DefaultNamespace));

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
