// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Publishing.for_StageApplicationExport;

public class when_exporting_a_model_with_external_service_sinks : given.an_exportable_model
{
    const string WithServices = """
        service CustomersApi http
          allow writes
          operation PutCustomer upsert PUT /customers/{key}
          operation GetCustomer read   GET /customers/{key}

        service Ledger grpc
          allow writes
          operation PutLine upsert ledger.Lines/Put
            key lineId
            idempotent
          operation GetLine read   ledger.Lines/Get
            key lineId

        sink Customers for readmodels
          external CustomersApi
            upsert PutCustomer
            read   GetCustomer
            replay allowed

        sink Reporting for readmodels

        concept Id : Uuid
        policy Members
          require role "Member"
        module Shop
          feature Orders
            slice StateChange PlaceOrder
              command PlaceOrder
                id Id generated identifier
                name String
                authorize Members
                produces event OrderPlaced
                  name String = name
                returns id
            slice StateView OrderLedger
              readmodel LedgerEntry
                sink Customers
                id   Id key
                name String
              projection BuildLedger => LedgerEntry
                from OrderPlaced
                  id   = $eventSourceId
                  name = name
        """;

    StageApplicationPackage _package = null!;

    void Because() => _package = StageApplicationExport.Export(Request(WithServices));

    [Fact] void should_list_the_services_in_declaration_order() => _package.Manifest.ExternalServices.ShouldEqual(new PackageExternalService("CustomersApi", PackageExternalService.Http), new PackageExternalService("Ledger", PackageExternalService.Grpc));
    [Fact] void should_name_the_service_of_an_external_sink() => _package.Manifest.Sinks.ShouldEqual(new PackageSink("Customers", PackageSink.ReadModels) { ExternalService = "CustomersApi" }, new PackageSink("Reporting", PackageSink.ReadModels));
    [Fact] void should_write_the_service_of_the_sink_and_not_an_empty_one() => _package.ManifestJson.ShouldContain("\"name\": \"Customers\",\n      \"kind\": \"readmodels\",\n      \"externalService\": \"CustomersApi\"\n    },\n    {\n      \"name\": \"Reporting\",\n      \"kind\": \"readmodels\"\n    }");
    [Fact] void should_write_each_service_with_its_protocol() => _package.ManifestJson.ShouldContain("\"externalServices\": [\n    {\n      \"name\": \"CustomersApi\",\n      \"protocol\": \"http\"\n    },\n    {\n      \"name\": \"Ledger\",\n      \"protocol\": \"grpc\"\n    }\n  ]");
    [Fact] void should_read_the_services_back() => PackageManifestJson.Read(_package.ManifestJson).ExternalServices.SequenceEqual(_package.Manifest.ExternalServices!).ShouldBeTrue();
}
