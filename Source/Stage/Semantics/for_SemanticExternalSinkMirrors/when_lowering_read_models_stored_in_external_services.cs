// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Xunit;
using ChronicleExternalServices = Cratis.Chronicle.Contracts.ExternalServices;
using ChronicleSinks = Cratis.Chronicle.Contracts.Sinks;

namespace Cratis.Stage.Semantics.for_SemanticExternalSinkMirrors;

public class when_lowering_read_models_stored_in_external_services : Specification
{
    const string Source = """
        service CustomersApi http
          allow writes
          operation PutCustomer    upsert PUT    /customers/{key}
            header X-Tenant "acme"
          operation DeleteCustomer remove DELETE /customers/{key}
          operation GetCustomer    read   GET    /customers/{key}
            body none

        service Ledger grpc
          allow writes
          operation PutBalance upsert ledger.Balances/Put
            key balanceId
            body balance
            idempotent
          operation GetBalance read ledger.Balances/Get
            key balanceId

        service Unused http
          allow writes
          operation PutThing upsert PUT /things/{key}
          operation GetThing read   GET /things/{key}

        sink Customers for readmodels
          external CustomersApi
            upsert PutCustomer
            remove DeleteCustomer
            read   GetCustomer
            replay allowed

        sink Balances for readmodels
          external Ledger
            upsert PutBalance
            read   GetBalance
            replay none

        sink Reporting for readmodels

        concept PersonId : Uuid
        concept PersonName : String

        module Organization
          feature People
            slice StateView Directory
              event PersonRegistered
                personId PersonId
                name     PersonName
                nickname String?
              readmodel Listing
                sink Customers
                personId PersonId key
                name     PersonName
              projection BuildListing => Listing
                from PersonRegistered key personId
                  personId = personId
                  name     = name
              readmodel Balance
                sink Balances
                personId PersonId key
                nickname String?
              projection BuildBalance => Balance
                from PersonRegistered key personId
                  personId = personId
                  nickname = nickname
              readmodel Summary
                sink Reporting
                personId PersonId key
                name     PersonName
              projection BuildSummary => Summary
                from PersonRegistered key personId
                  personId = personId
                  name     = name
        """;

    ExternalSinkMirrors _result = null!;
    Func<string, string> _baseUrl = name => $"https://{name.ToLowerInvariant()}.example.com";

    void Because()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Model"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("model"), "model", "Model.play", Source);
        var compilation = new SemanticModelCompiler().Compile("Model", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join("; ", compilation.Diagnostics));
        var model = ExecutableSemanticModel.Create(compilation.Value!.Model.LanguageVersion, compilation.Value.Model.SemanticVersion, compilation.Value.Model.Application);
        var plan = SemanticExecutionPlan.Compile(model).Plan;
        _result = SemanticExternalSinkMirrors.Lower(plan, RealizedSinks.From(compilation.Value), _baseUrl);
    }

    ChronicleExternalServices.ExternalServiceDefinition Http => _result.Services.Single(service => service.Name == "CustomersApi");
    ChronicleExternalServices.ExternalServiceDefinition Grpc => _result.Services.Single(service => service.Name == "Ledger");

    [Fact] void should_register_only_the_services_a_chosen_sink_names() => _result.Services.Select(service => service.Name).ShouldEqual("CustomersApi", "Ledger");
    [Fact] void should_register_the_http_service_where_the_caller_says_it_is() => Http.Endpoint.Http!.Url.ShouldEqual("https://customersapi.example.com");
    [Fact] void should_register_the_http_service_as_http() => Http.Endpoint.Type.ShouldEqual(ChronicleExternalServices.ExternalServiceEndpointType.Http);
    [Fact] void should_allow_writes() => Http.Endpoint.Writes!.AllowWrites.ShouldBeTrue();
    [Fact]
    void should_lower_an_http_upsert_with_its_verb_route_and_headers() => (Http.Endpoint.Writes!.Operations["PutCustomer"].Role, Http.Endpoint.Writes.Operations["PutCustomer"].Method, Http.Endpoint.Writes.Operations["PutCustomer"].Route, Http.Endpoint.Writes.Operations["PutCustomer"].Headers["X-Tenant"], Http.Endpoint.Writes.Operations["PutCustomer"].Body)
        .ShouldEqual((ChronicleExternalServices.ExternalServiceOperationRole.Upsert, "PUT", "/customers/{key}", "acme", ChronicleExternalServices.ExternalServiceOperationBody.ReadModel));
    [Fact] void should_lower_an_http_remove() => Http.Endpoint.Writes!.Operations["DeleteCustomer"].Role.ShouldEqual(ChronicleExternalServices.ExternalServiceOperationRole.Remove);
    [Fact] void should_send_no_body_when_the_model_says_so() => Http.Endpoint.Writes!.Operations["GetCustomer"].Body.ShouldEqual(ChronicleExternalServices.ExternalServiceOperationBody.Empty);
    [Fact] void should_register_the_grpc_service_as_grpc() => Grpc.Endpoint.Type.ShouldEqual(ChronicleExternalServices.ExternalServiceEndpointType.Grpc);
    [Fact]
    void should_lower_a_grpc_upsert_with_its_method_and_fields() => (Grpc.Endpoint.Writes!.Operations["PutBalance"].Method, Grpc.Endpoint.Writes.Operations["PutBalance"].KeyField, Grpc.Endpoint.Writes.Operations["PutBalance"].BodyField, Grpc.Endpoint.Writes.Operations["PutBalance"].Route)
        .ShouldEqual(("ledger.Balances/Put", "balanceId", "balance", string.Empty));
    [Fact] void should_lower_a_grpc_read() => Grpc.Endpoint.Writes!.Operations["GetBalance"].Role.ShouldEqual(ChronicleExternalServices.ExternalServiceOperationRole.Read);
    [Fact] void should_mirror_the_projected_read_model_in_the_external_service_sink() => _result.Mirrors.Select(mirror => mirror.ReadModel.Sink.TypeId).ShouldEqual("ExternalService");
    [Fact] void should_name_the_service_and_its_operations_in_the_sink() => (Sink.Service, Sink.Upsert, Sink.Remove, Sink.Read).ShouldEqual(("CustomersApi", "PutCustomer", "DeleteCustomer", "GetCustomer"));
    [Fact] void should_allow_replay_when_the_model_does() => Sink.Replay.ShouldEqual(ChronicleSinks.ExternalServiceReplay.Allowed);
    [Fact] void should_mirror_the_read_model_with_its_projection() => _result.Mirrors.Single().Projection.ReadModel.ShouldEqual(_result.Mirrors.Single().ReadModel.Type.Identifier);
    [Fact] void should_leave_a_read_model_the_mirror_cannot_express_in_process() => _result.NotMirrored.Select(left => left.ReadModel).ShouldEqual("Balance");
    [Fact] void should_say_why_it_is_left_in_process() => _result.NotMirrored.Single().Reason.ShouldNotBeEmpty();
    [Fact] void should_not_mirror_a_read_model_in_a_kernel_sink() => _result.Mirrors.Count.ShouldEqual(1);

    ChronicleSinks.ExternalServiceSinkConfiguration Sink => _result.Mirrors.Single().ReadModel.Sink.ExternalService!;
}
