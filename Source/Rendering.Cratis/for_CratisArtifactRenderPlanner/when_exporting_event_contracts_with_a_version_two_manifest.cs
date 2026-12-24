// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_exporting_event_contracts_with_a_version_two_manifest : Specification
{
    string _legacy = null!;
    bool _read;
    string? _roundTrip;

    void Establish()
    {
        const string properties = """[{"name":"orderIds","kind":"collection","primitive":"Uuid","type":null,"optional":false,"element":"primitive"}]""";
        var shape = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(properties)));
        _legacy = $$"""
            {
              "version": 2,
              "eventStore": "shipping",
              "project": "Shipping.Events.Contracts.csproj",
              "types": [],
              "events": [
                {
                  "id": "ShipmentDispatched",
                  "generation": 1,
                  "type": "Shipping.Orders.ShipmentDispatched",
                  "shape": "{{shape}}",
                  "properties": [
                    {
                      "name": "orderIds",
                      "kind": "collection",
                      "primitive": "Uuid",
                      "type": null,
                      "optional": false,
                      "element": "primitive"
                    }
                  ]
                }
              ],
              "definitions": []
            }
            """ + '\n';
    }

    void Because()
    {
        _read = OriginContractsManifest.TryRead(_legacy, out var decoded);
        _roundTrip = decoded?.Write();
    }

    [Fact] void should_read_the_legacy_manifest() => _read.ShouldBeTrue();
    [Fact] void should_keep_the_version_two_property_hash_and_wire_bytes() => _roundTrip.ShouldEqual(_legacy);
}
#endif
