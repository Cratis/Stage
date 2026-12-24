// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;

public class origin_contract_imports : a_translation_specification_application
{
    const string ContractsFolder = "Shipping.Events.Contracts";
    protected const string Project = $"{ContractsFolder}.csproj";
    protected const string ProjectPath = $"../../Shipping/{Project}";

    protected CratisPlanResult PlanImport(string path, string text, ExecutableSemanticModel? consumer = null)
    {
        var model = consumer ?? _model;
        return CratisRendering.PlanFrom(
            new LoadedSemanticModel(model, SemanticExecutionPlan.Compile(model).Plan),
            new([PlanSelectionEntry.Module(model.Application.Modules.Single().Name)]),
            new(model.Application.Name, "Contracts", "Contracts") { OriginContracts = [new(path, text)] });
    }

    protected SemanticEventContract ForeignEvent(ExecutableSemanticModel? consumer = null) =>
        (consumer ?? _model).Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Events).Single(contract => contract.Origin is not null);

    private protected OriginContractsManifest Manifest(string originPrimitive)
    {
        var contract = ForeignEvent();
        var property = new OriginContractProperty(contract.Properties.Single(property => property.Name == "orderId").Name, "primitive", originPrimitive, null, false);
        return new(1, contract.Origin!, Project, [], [new(contract.StoredName ?? Identifiers.ToPascalCase(contract.Name), contract.Revision.Value, "Shipping.Orders.ShipmentDispatched", OriginContractsManifest.Shape([property]), [property])]);
    }

    private protected static OriginContractsManifest WithEventProperties(OriginContractsManifest manifest, ImmutableArray<OriginContractProperty> properties)
    {
        var contract = manifest.Events.Single();
        return manifest with { Events = [contract with { Properties = properties, Shape = OriginContractsManifest.Shape(properties) }] };
    }

    private protected (OriginContractsManifest Manifest, ExecutableSemanticModel Model) DeliveryManifest(bool recursive = false, bool includeMarkings = false)
    {
        var origin = when_capturing_an_event_from_imported_origin_contracts.OriginModel();
        var delivery = origin.Application.Types.Single();
        var source = origin.Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Events)
            .Single(contract => contract.Name == "ShipmentDispatched");
        var properties = source.Properties.Where(property => property.Name != "orderId").ToArray();
        var foreign = ForeignEvent();
        var application = TransformSlices(_model.Application, slice => slice with
        {
            Events = [.. slice.Events.Select(contract => contract.Id == foreign.Id ? contract with { Properties = contract.Properties.AddRange(properties) } : contract)],
            Specifications = []
        });
        var recursiveProperty = source.Properties.Single(property => property.Name == "delivery") with
        {
            Id = SemanticId.Create(SemanticKind.Property, "parent-delivery"),
            Name = "parent",
            Type = source.Properties.Single(property => property.Name == "delivery").Type with { IsOptional = true }
        };
        if (recursive) delivery = delivery with { Properties = delivery.Properties.Add(recursiveProperty) };
        var model = ExecutableSemanticModel.Create(origin.LanguageVersion, origin.SemanticVersion, application with
        {
            Concepts = [.. application.Concepts, .. origin.Application.Concepts],
            Types = [.. application.Types, delivery]
        });
        var options = new CratisRenderingOptions("Shipping", "Shipping");
        var request = new ArtifactRenderRequest(
            origin,
            SemanticExecutionPlan.Compile(origin).Plan,
            CratisRendering.CreateProfile(origin.Application.Name, options),
            new(ArtifactRenderScopeKind.Application, origin.Application.Id));
        var originContext = new SemanticApplicationContext(request, options);
        var contractManifest = Manifest("Uuid");
        var scalar = contractManifest.Events.Single().Properties.Single();
        if (includeMarkings) scalar = scalar with { Compliance = [] };
        ImmutableArray<OriginContractProperty> propertiesAtOrigin = [scalar, .. properties.Select(property => SemanticOriginContractsExport.Property(property, originContext, includeMarkings))];
        var enumConcept = origin.Application.Concepts.Single(concept => concept.Name == "CarrierKind");
        var manifest = contractManifest with
        {
            Version = includeMarkings ? 3 : 2,
            Types = ["Shipping.Common.CarrierKind", "Shipping.Common.Delivery", "Shipping.Common.ShipmentOrderId"],
            Definitions = [OriginContractDefinition.Create("Shipping.Common.CarrierKind", "enum", [.. SemanticEnumMembers.Effective(enumConcept)], []),
                OriginContractDefinition.Create("Shipping.Common.Delivery", "composite", [], [.. delivery.Properties.Select(property => SemanticOriginContractsExport.Property(property, originContext, includeMarkings))])],
            Events = [contractManifest.Events.Single() with { Properties = propertiesAtOrigin, Shape = OriginContractsManifest.Shape(propertiesAtOrigin) }]
        };
        return (manifest, model);
    }

    private protected static ArtifactRenderPlan PlanSelected(OriginContractsManifest manifest, LoadedSemanticModel loaded, bool application = false)
    {
        var model = loaded.Model;
        var profile = CratisRendering.CreateProfile(model.Application.Name, new("Contracts", "Contracts"));
        var scope = application ? new ArtifactRenderScope(ArtifactRenderScopeKind.Application, model.Application.Id) :
            new ArtifactRenderScope(ArtifactRenderScopeKind.Module, model.Application.Modules[0].Id);
        var request = new ArtifactRenderRequest(model, loaded.Plan, CratisRendering.WithOriginContracts(profile, [new(ProjectPath, manifest.Write())]), scope)
        {
            ImplementationRequirements = loaded.ImplementationRequirements,
            ImplementationContents = loaded.ImplementationContents,
            TypedContextDescriptors = loaded.TypedContextDescriptors
        };
        return new CratisArtifactRenderPlanner().Plan(request);
    }

    protected static Task<LoadedSemanticModel> LoadWithReducer(string? line = null, string additionalTypes = "")
    {
        const string consumer = """
            concept OrderId : Uuid
            concept CarrierKind : Enum
              rail = -1
              road = 90
            module Integration
              feature Translation
                slice Translate TrackShipments
                  direction inbound
                  event ShipmentDispatched from "shipping"
                    orderId OrderId
                    carrier CarrierKind
                  event OrderDispatched
                    orderId OrderId
                  capture ShipmentTracking
                    source events
                      from ShipmentDispatched
                    key orderId
                    append OrderDispatched
                      orderId = $.orderId
            """;
        var reducer = when_rendering_a_pure_reducer.Source;
        if (line is not null) reducer = reducer.Replace("return new Total", $"{line}\n          return new Total", StringComparison.Ordinal);

        // Load both modules in one compilation so the reducer descriptors identify the rendered model revision.
        return when_rendering_a_pure_reducer.Load($"{additionalTypes}{consumer}\n{reducer}");
    }
}
#endif
