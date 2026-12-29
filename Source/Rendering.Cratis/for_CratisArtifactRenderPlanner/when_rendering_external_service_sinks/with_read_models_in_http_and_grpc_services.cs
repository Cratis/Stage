// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks;

public class with_read_models_in_http_and_grpc_services : Specification
{
    SemanticCompilation _compilation = null!;
    ArtifactRenderPlan _plan = null!;

    void Establish() => _compilation = a_model_with_external_service_sinks.Compile(a_model_with_external_service_sinks.Services + a_model_with_external_service_sinks.Source);

    void Because() => _plan = a_model_with_external_service_sinks.Plan(_compilation);

    static string Chain(params string[] lines) => string.Join('\n', lines.Select(line => $"                {line}"));

    string Registration => a_model_with_external_service_sinks.Text(_plan, "GeneratedExternalServices/Registration.cs");

    [Fact] void should_render_successfully() => Assert.True(_plan.Success, string.Join("; ", _plan.Diagnostics));
    [Fact] void should_store_the_projected_read_model_in_the_http_service() => a_model_with_external_service_sinks.Text(_plan, "Directory.cs").ShouldContain("[ExternalServiceSink(\"CustomersApi\", \"PutCustomer\", Remove = \"DeleteCustomer\", Read = \"GetCustomer\", Replay = ExternalServiceReplay.Allowed)]");
    [Fact] void should_store_the_second_read_model_in_the_grpc_service_without_replay() => a_model_with_external_service_sinks.Text(_plan, "Balances.cs").ShouldContain("[ExternalServiceSink(\"Ledger\", \"PutBalance\", Read = \"GetBalance\", Replay = ExternalServiceReplay.None)]");
    [Fact] void should_not_also_mark_a_kernel_sink() => a_model_with_external_service_sinks.Text(_plan, "Directory.cs").ShouldNotContain("[Sink(");
    [Fact]
    void should_register_the_http_service_with_its_typed_operations() => Registration.ShouldContain(Chain(
        ".Http(url)",
        ".AllowWrites()",
        ".HttpUpsert(\"PutCustomer\", new global::System.Net.Http.HttpMethod(\"PUT\"), \"/customers/{key}\", operation => operation.WithHeader(\"X-Tenant\", \"acme\"))",
        ".HttpRemove(\"DeleteCustomer\", new global::System.Net.Http.HttpMethod(\"DELETE\"), \"/customers/{key}\")",
        ".HttpRead(\"GetCustomer\", new global::System.Net.Http.HttpMethod(\"GET\"), \"/customers/{key}\", operation => operation.WithoutBody());"));
    [Fact]
    void should_register_the_grpc_service_with_its_typed_operations() => Registration.ShouldContain(Chain(
        ".Grpc(url)",
        ".AllowWrites()",
        ".GrpcUpsert(\"PutBalance\", \"ledger.Balances/Put\", \"balanceId\", bodyField: \"balance\")",
        ".GrpcRead(\"GetBalance\", \"ledger.Balances/Get\", \"balanceId\");"));
    [Fact] void should_read_the_service_address_from_configuration() => Registration.ShouldContain("configuration[\"ExternalServices:CustomersApi:BaseUrl\"]");
    [Fact] void should_read_an_optional_token_from_configuration_and_never_write_one() => Registration.ShouldContain("configuration[\"ExternalServices:CustomersApi:BearerToken\"]");
    [Fact] void should_start_the_registration_with_the_application() => a_model_with_external_service_sinks.Text(_plan, "Program.cs").ShouldContain("GeneratedProvides.Registration.Register(builder.Services);\nOrganization.GeneratedExternalServices.Registration.Register(builder.Services);");
    [Fact] void should_give_each_service_a_development_address() => a_model_with_external_service_sinks.Text(_plan, "appsettings.json").ShouldContain("\"CustomersApi\": {\n      \"BaseUrl\": \"http://localhost:9000\"");
    [Fact] void should_configure_no_kernel_sink() => a_model_with_external_service_sinks.Text(_plan, "docker-compose.yml").ShouldNotContain("Sinks__Configurations");
    [Fact] void should_map_no_mongodb_sink_for_the_application() => a_model_with_external_service_sinks.Text(_plan, "appsettings.json").ShouldNotContain("\"Sinks\"");
    [Fact] void should_document_the_configuration() => a_model_with_external_service_sinks.Text(_plan, "README.md").ShouldContain("ExternalServices:<Name>:BearerToken");
}
#endif
