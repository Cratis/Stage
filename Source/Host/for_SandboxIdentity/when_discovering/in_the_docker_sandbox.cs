// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SandboxIdentity.when_discovering;

public class in_the_docker_sandbox : given.a_sandbox_host
{
    HttpStatusCode _commandCatalog;
    HttpStatusCode _queryCatalog;
    HttpStatusCode _authorizationManifest;
    HttpStatusCode _usersCatalog;
    HttpStatusCode _tenantsCatalog;
    HttpStatusCode _identityDetailsSchema;

    async Task Because()
    {
        _commandCatalog = await Get("/.cratis/commands");
        _queryCatalog = await Get("/.cratis/queries");
        _authorizationManifest = await Get("/.cratis/authorization");
        _usersCatalog = await Get("/.cratis/users");
        _tenantsCatalog = await Get("/.cratis/tenants");
        _identityDetailsSchema = await Get("/.cratis/identity-details/schema");
    }

    [Fact] void should_serve_the_command_catalog_anonymously() => _commandCatalog.ShouldEqual(HttpStatusCode.OK);
    [Fact] void should_serve_the_query_catalog_anonymously() => _queryCatalog.ShouldEqual(HttpStatusCode.OK);
    [Fact] void should_serve_the_authorization_manifest_anonymously() => _authorizationManifest.ShouldEqual(HttpStatusCode.OK);
    [Fact] void should_serve_the_users_catalog_anonymously() => _usersCatalog.ShouldEqual(HttpStatusCode.OK);
    [Fact] void should_serve_the_tenants_catalog_anonymously() => _tenantsCatalog.ShouldEqual(HttpStatusCode.OK);
    [Fact] void should_serve_the_identity_details_schema_anonymously() => _identityDetailsSchema.ShouldEqual(HttpStatusCode.OK);
}
