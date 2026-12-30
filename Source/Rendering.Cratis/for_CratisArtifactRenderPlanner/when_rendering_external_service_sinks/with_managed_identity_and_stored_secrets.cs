// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks;

/// <summary>
/// Renders the managed identity of a service and the stored secrets its operations name, and the way a deployment supplies the secrets: names only, never values.
/// </summary>
public class with_managed_identity_and_stored_secrets : Specification
{
    internal const string Services = """
        service CustomersApi http
          allow writes
          managed identity scope "api://customers/.default" client "6f1b7a52-3c19-4c8e-9d3a-0b6f2d1e8a47"
          operation PutCustomer    upsert PUT    /customers/{key}
            header X-Tenant "acme"
            header X-Api-Key secret "customers-api-key"
            body signature secret "customer-{key}-signature"
          operation DeleteCustomer remove DELETE /customers/{key}
            header X-Api-Key secret "customers-api-key"
          operation GetCustomer    read   GET    /customers/{key}
            body none

        service Ledger grpc
          allow writes
          managed identity scope "api://ledger/.default"
          operation PutBalance upsert ledger.Balances/Put
            key balanceId
            body balance
            idempotent
          operation GetBalance read ledger.Balances/Get
            key balanceId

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

        """;

    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = a_model_with_external_service_sinks.Plan(a_model_with_external_service_sinks.Compile(Services + a_model_with_external_service_sinks.Source));

    string Text(string name) => a_model_with_external_service_sinks.Text(_plan, name);

    string EnvironmentEntry(string key)
    {
        var text = Text(".runtime/environment.json");
        var start = text.IndexOf($"\"key\": \"{key}\"", StringComparison.Ordinal);
        return text[start..text.IndexOf('}', start)];
    }

    string Registration => Text("GeneratedExternalServices/Registration.cs");

    [Fact] void should_render_successfully() => Assert.True(_plan.Success, string.Join("; ", _plan.Diagnostics));
    [Fact] void should_authorize_with_the_identity_and_the_client_when_both_are_stated() => Registration.ShouldContain(".WithManagedIdentity(\"api://customers/.default\", \"6f1b7a52-3c19-4c8e-9d3a-0b6f2d1e8a47\")");
    [Fact] void should_authorize_with_the_scope_alone_when_no_client_is_stated() => Registration.ShouldContain(".WithManagedIdentity(\"api://ledger/.default\")");
    [Fact] void should_name_the_secret_of_a_header() => Registration.ShouldContain("operation => operation.WithHeader(\"X-Tenant\", \"acme\").WithSecretHeader(\"X-Api-Key\", \"customers-api-key\").WithSecretValue(\"signature\", \"customer-{key}-signature\"))");
    [Fact] void should_name_the_secret_of_a_header_on_a_remove() => Registration.ShouldContain(".HttpDeleteRemove(\"DeleteCustomer\", \"/customers/{key}\", operation => operation.WithSecretHeader(\"X-Api-Key\", \"customers-api-key\"))");
    [Fact] void should_store_the_secrets_before_registering_the_service() => Registration.IndexOf("await ProvideSecrets(eventStore, secrets[name]);", StringComparison.Ordinal).ShouldBeLessThan(Registration.IndexOf("ExternalServices.Register(name, configure)", StringComparison.Ordinal));
    [Fact] void should_provision_a_named_secret_from_the_deployment() => Registration.ShouldContain("[\"CustomersApi\"] = [\"customers-api-key\"],");
    [Fact] void should_leave_a_per_instance_secret_to_the_operator() => Registration.ShouldNotContain("\"customer-{key}-signature\"]");
    [Fact] void should_leave_a_service_without_secrets_with_none_to_provide() => Registration.ShouldContain("[\"Ledger\"] = [],");
    [Fact] void should_set_the_secret_through_the_event_store() => Registration.ShouldContain("await eventStore.Secrets.Set(name, value);");
    [Fact] void should_read_the_value_from_the_environment_key() => Registration.ShouldContain("ReadSecret(\"storedSecrets.\" + name)");
    [Fact] void should_never_log_a_value() => Registration.ShouldNotContain("LogInformation(logger, \"{Value}");
    [Fact] void should_list_each_secret_once_in_the_environment() => Text(".runtime/environment.json").ShouldContain("\"key\": \"storedSecrets.customers-api-key\"");
    [Fact] void should_mark_the_environment_secret_as_a_secret() => EnvironmentEntry("storedSecrets.customers-api-key").ShouldContain("\"secret\": true");
    [Fact] void should_list_the_per_instance_secret_in_the_environment() => Text(".runtime/environment.json").ShouldContain("\"key\": \"storedSecrets.customer-{key}-signature\"");
    [Fact] void should_name_where_a_provisioned_secret_is_read_from() => Text(".runtime/environment.json").ShouldContain("Cratis:Environment:storedSecrets.customers-api-key");
    [Fact] void should_document_the_managed_identity_for_the_operator() => Text("README.md").ShouldContain("api://customers/.default");
    [Fact] void should_document_the_stored_secrets() => Text("README.md").ShouldContain("### Stored secrets");
    [Fact] void should_document_the_per_instance_secret_as_an_operator_step() => Text("README.md").ShouldContain("| `customer-{key}-signature` | the operator, one secret per instance");
}
#endif
