// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text.Json;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_exporting_event_contracts : given.a_translation_application
{
    const string Project = "Contracts.Events.Contracts";
    const string ManifestPath = $"{Project}/{Project}.json";

    [Fact]
    void should_describe_only_the_origins_public_events_in_constructor_order()
    {
        var plan = Plan(_model);
        Assert.True(plan.Success, string.Join('\n', plan.Diagnostics));
        var expected = _model.Application.Modules.Single().Features.Single().Slices.Single(slice => slice.Name == "PublishOrderShipped").Events.Single();
        var artifact = plan.Artifacts.Single(artifact => artifact.RelativePath == ManifestPath);
        using var document = JsonDocument.Parse(artifact.Bytes.AsMemory());
        var manifest = document.RootElement;
        var contract = manifest.GetProperty("events").EnumerateArray().Single();

        manifest.GetProperty("version").GetInt32().ShouldEqual(1);
        manifest.GetProperty("eventStore").GetString().ShouldEqual(_model.Application.Name);
        manifest.GetProperty("project").GetString().ShouldEqual($"{Project}.csproj");
        contract.GetProperty("id").GetString().ShouldEqual(expected.StoredName ?? Identifiers.ToPascalCase(expected.Name));
        Assert.Equal(expected.Revision.Value, contract.GetProperty("generation").GetUInt32());
        contract.GetProperty("type").GetString().ShouldEqual("Contracts.Integration.Translation.PublishOrderShipped.OrderShipped");
        Assert.Equal(expected.Properties.Select(property => property.Name), contract.GetProperty("properties").EnumerateArray().Select(property => property.GetProperty("name").GetString()));
    }

    [Fact]
    void should_keep_the_version_one_property_hash_and_wire_bytes()
    {
        const string properties = """[{"name":"orderId","kind":"primitive","primitive":"Uuid","type":null,"optional":false}]""";
        var shape = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(properties)));
        var legacy = $$"""
            {
              "version": 1,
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
                      "name": "orderId",
                      "kind": "primitive",
                      "primitive": "Uuid",
                      "type": null,
                      "optional": false
                    }
                  ]
                }
              ]
            }
            """ + '\n';

        Assert.True(OriginContractsManifest.TryRead(legacy, out var decoded));
        Assert.Equal(legacy, Assert.IsType<OriginContractsManifest>(decoded).Write());
    }

    [Fact]
    void should_describe_the_public_payloads_shared_type_shapes()
    {
        var model = when_capturing_an_event_from_imported_origin_contracts.OriginModel();
        var execution = SemanticExecutionPlan.Compile(model);
        Assert.True(execution.Success, string.Join(Environment.NewLine, execution.Issues));
        var plan = CratisRendering.Plan(model, execution.Plan, new(ArtifactRenderScopeKind.Application, model.Application.Id), new("Shipping", "Shipping"));
        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        var artifact = plan.Artifacts.Single(artifact => artifact.RelativePath.EndsWith(".Events.Contracts.json", StringComparison.Ordinal));
        Assert.True(OriginContractsManifest.TryRead(System.Text.Encoding.UTF8.GetString(artifact.Bytes.AsSpan()), out var decoded));
        var manifest = Assert.IsType<OriginContractsManifest>(decoded);
        Assert.Equal(2, manifest.Version);
        var @event = Assert.Single(manifest.Events);
        var carrier = @event.Properties.Single(property => property.Name == "carrier");
        var carriers = @event.Properties.Single(property => property.Name == "carriers");
        Assert.Equal("collection", carriers.Kind);
        Assert.Equal("enum", carriers.Element);
        Assert.Equal(carrier.Type, carriers.Type);
        var enumDefinition = manifest.Definitions.Single(definition => definition.Type == carrier.Type);
        Assert.Collection(enumDefinition.Members, member => Assert.Equal(new OriginContractEnumMember("Rail", -1), member), member => Assert.Equal(new OriginContractEnumMember("Road", 90), member));
        var composite = manifest.Definitions.Single(definition => definition.Kind == "composite");
        Assert.Equal(["label", "carrier", "note"], composite.Properties.Select(property => property.Name));
        Assert.Equal(carrier.Type, composite.Properties[1].Type);
    }

    [Fact]
    void should_omit_the_manifest_when_only_private_and_foreign_events_remain()
    {
        var consumer = Transform(_model, slice => slice, include: slice => slice.Name != "PublishOrderShipped");
        var plan = Plan(consumer);
        Assert.True(plan.Success, string.Join('\n', plan.Diagnostics));
        plan.Artifacts.ShouldNotContain(artifact => artifact.RelativePath == ManifestPath);
    }
}
#endif
