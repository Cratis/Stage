// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Xunit;
using ChronicleExternalServices = Cratis.Chronicle.Contracts.ExternalServices;

namespace Cratis.Stage.Semantics.for_SemanticExternalSinkMirrors;

/// <summary>
/// The managed identity, stored secret names and stated idempotency of a service reach the Chronicle contract the kernel registers,
/// as names and choices only: the sandbox mirror never carries a secret value.
/// </summary>
public class when_lowering_services_with_managed_identity_secrets_and_idempotency : Specification
{
    const string Source = """
        service Customers http
          allow writes
          managed identity scope "api://customers/.default" client "6f1b7a52-3c19-4c8e-9d3a-0b6f2d1e8a47"
          operation PostCustomer upsert POST /customers/{key}
            header X-Tenant "acme"
            header X-Api-Key secret "customers-api-key"
            body signature secret "customer-{key}-signature"
            idempotent
          operation PutCustomer  upsert PUT /customers/{key}
            not idempotent
          operation GetCustomer  read   GET /customers/{key}

        service Plain http
          allow writes
          operation PutCustomer upsert PUT /customers/{key}
          operation GetCustomer read   GET /customers/{key}

        sink Posted for readmodels
          external Customers
            upsert PostCustomer
            read   GetCustomer

        sink Put for readmodels
          external Plain
            upsert PutCustomer
            read   GetCustomer

        concept PersonId : Uuid
        concept PersonName : String

        module Organization
          feature People
            slice StateView Directory
              event PersonRegistered
                personId PersonId
                name     PersonName
              readmodel PostedListing
                sink Posted
                personId PersonId key
                name     PersonName
              projection BuildPosted => PostedListing
                from PersonRegistered key personId
                  personId = personId
                  name     = name
              readmodel PlainListing
                sink Put
                personId PersonId key
                name     PersonName
              projection BuildPlain => PlainListing
                from PersonRegistered key personId
                  personId = personId
                  name     = name
        """;

    ExternalSinkMirrors _result = null!;

    void Because()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Model"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("model"), "model", "Model.play", Source);
        var compilation = new SemanticModelCompiler().Compile("Model", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join("; ", compilation.Diagnostics));
        var model = ExecutableSemanticModel.Create(compilation.Value!.Model.LanguageVersion, compilation.Value.Model.SemanticVersion, compilation.Value.Model.Application);
        var plan = SemanticExecutionPlan.Compile(model).Plan;
        _result = SemanticExternalSinkMirrors.Lower(plan, RealizedSinks.From(compilation.Value), name => $"https://{name.ToLowerInvariant()}.example.com");
    }

    ChronicleExternalServices.ExternalServiceDefinition Service(string name) => _result.Services.Single(service => service.Name == name);

    ChronicleExternalServices.ExternalServiceOperation Operation(string service, string name) => Service(service).Endpoint.Writes.Operations[name];

    [Fact] void should_send_the_managed_identity_scope() => Service("Customers").Endpoint.Http.ManagedIdentity!.Scope.ShouldEqual("api://customers/.default");
    [Fact] void should_send_the_managed_identity_client() => Service("Customers").Endpoint.Http.ManagedIdentity!.ClientId.ShouldEqual("6f1b7a52-3c19-4c8e-9d3a-0b6f2d1e8a47");
    [Fact] void should_send_no_managed_identity_for_a_service_without_one() => Service("Plain").Endpoint.Http.ManagedIdentity.ShouldBeNull();
    [Fact] void should_send_the_secret_header_as_a_name() => Operation("Customers", "PostCustomer").HeaderSecrets["X-Api-Key"].ShouldEqual("customers-api-key");
    [Fact] void should_send_the_secret_body_property_as_a_name_with_its_placeholder() => Operation("Customers", "PostCustomer").BodySecrets["signature"].ShouldEqual("customer-{key}-signature");
    [Fact] void should_keep_the_literal_header_separate_from_the_secrets() => Operation("Customers", "PostCustomer").Headers.Keys.ShouldContainOnly("X-Tenant");
    [Fact] void should_send_the_stated_idempotent() => Operation("Customers", "PostCustomer").Idempotency.ShouldEqual(ChronicleExternalServices.ExternalServiceOperationIdempotency.Idempotent);
    [Fact] void should_send_the_stated_not_idempotent() => Operation("Customers", "PutCustomer").Idempotency.ShouldEqual(ChronicleExternalServices.ExternalServiceOperationIdempotency.NotIdempotent);
    [Fact] void should_leave_an_unstated_operation_unspecified_for_the_kernel_to_resolve() => Operation("Plain", "PutCustomer").Idempotency.ShouldEqual(ChronicleExternalServices.ExternalServiceOperationIdempotency.Unspecified);
    [Fact] void should_send_no_secrets_for_an_operation_without_any() => Operation("Plain", "PutCustomer").HeaderSecrets.Count.ShouldEqual(0);
}
