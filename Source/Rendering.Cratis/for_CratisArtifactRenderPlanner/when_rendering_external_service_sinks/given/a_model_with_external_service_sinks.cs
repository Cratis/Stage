// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_named_sinks.given;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks.given;

/// <summary>
/// Compiles a directory whose listing is stored in an HTTP external service and whose balance, projected from adjustments, is stored in a gRPC one.
/// </summary>
internal static class a_model_with_external_service_sinks
{
    internal const string Services = """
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

    internal const string Source = """
        concept PersonId   : Uuid
        concept PersonName : String

        module Organization
          feature People
            slice StateChange RegisterPerson
              command RegisterPerson
                personId PersonId identifier
                name     PersonName
                produces PersonRegistered
                  for personId
                  name = name
              event PersonRegistered
                name PersonName
          feature Chart
            slice StateView Directory
              readmodel Listing
                sink Customers
                id   PersonId key
                name PersonName
              projection BuildListing => Listing
                from PersonRegistered
                  id   = $eventSourceId
                  name = name
          feature Money
            slice StateChange RecordAdjustment
              command RecordAdjustment
                id Uuid identifier
                amount Decimal
                produces AdjustmentRecorded
                  for id
                  id = id
                  amount = amount
              event AdjustmentRecorded
                id Uuid
                amount Decimal
            slice StateView Balances
              readmodel Balance
                sink Balances
                balanceId Uuid key
                amount Decimal
              projection BuildBalance => Balance
                from AdjustmentRecorded key id
                  balanceId = id
                  amount    = amount
        """;

    /// <summary>
    /// The model without the sink directives, still declaring the services and sinks.
    /// </summary>
    internal static string WithoutChoices => Source
        .Replace("        sink Customers\n", string.Empty, StringComparison.Ordinal)
        .Replace("        sink Balances\n", string.Empty, StringComparison.Ordinal);

    internal static SemanticCompilation Compile(string source) => a_model_with_named_sinks.Compile(source);

    internal static ArtifactRenderPlan Plan(SemanticCompilation compilation) => a_model_with_named_sinks.Plan(compilation);

    internal static string Text(ArtifactRenderPlan plan, string name) => a_model_with_named_sinks.Text(plan, name);
}
#endif
