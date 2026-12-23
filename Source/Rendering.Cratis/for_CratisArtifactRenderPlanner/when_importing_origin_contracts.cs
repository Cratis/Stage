// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Realization;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_importing_origin_contracts : given.a_translation_specification_application
{
    const string ContractsFolder = "Shipping.Events.Contracts";
    const string Project = $"{ContractsFolder}.csproj";
    const string ProjectPath = $"../../Shipping/{Project}";

    [Fact]
    void should_refuse_a_mismatched_contract()
    {
        var result = PlanImport(ProjectPath, Manifest("Text").Write());

        result.Success.ShouldBeFalse();
        Assert.Empty(result.Artifacts);
        result.Diagnostics.Single(diagnostic => diagnostic.Code == "STAGE-IMPORT-001").Artifact.ShouldEqual(ForeignEvent().Id);
    }

    [Fact]
    void should_reject_an_invalid_manifest_for_a_profile() =>
        Assert.Throws<InvalidArtifactRenderContract>(() => CratisRendering.WithOriginContracts(CratisRendering.CreateProfile("Contracts", new CratisRenderingOptions("Contracts", "Contracts")), [new(ProjectPath, "{}")]));

    [Theory]
    [InlineData("unknown version")]
    [InlineData("duplicate member")]
    [InlineData("unknown member")]
    [InlineData("invalid CLR name")]
    [InlineData("wrong shape")]
    [InlineData("size limit")]
    [InlineData("event limit")]
    [InlineData("missing definitions")]
    [InlineData("missing definition")]
    [InlineData("unknown element")]
    [InlineData("wrong definition shape")]
    [InlineData("version 1 with definitions")]
    [InlineData("absolute path")]
    [InlineData("drive path")]
    [InlineData("backslash")]
    [InlineData("traversal")]
    [InlineData("MSBuild expression")]
    [InlineData("wrong project")]
    public void should_refuse_invalid_import_options(string failure)
    {
        var manifest = Manifest("Uuid");
        var contract = manifest.Events.Single();
        var text = failure switch
        {
            "unknown version" => (manifest with { Version = 3 }).Write(),
            "duplicate member" => manifest.Write().Insert(1, "\"version\":1,"),
            "unknown member" => manifest.Write().Insert(1, "\"extra\":1,"),
            "invalid CLR name" => (manifest with { Events = [contract with { Type = "Shipping.Class;" }] }).Write(),
            "wrong shape" => (manifest with { Events = [contract with { Shape = new string('0', 64) }] }).Write(),
            "size limit" => new string(' ', (1024 * 1024) + 1),
            "event limit" => (manifest with { Events = [.. Enumerable.Range(0, 4097).Select(index => new OriginContractEvent($"E{index}", 1, $"Shipping.E{index}", OriginContractsManifest.Shape([]), []))] }).Write(),
            "missing definitions" => (manifest with { Version = 2 }).Write(),
            "missing definition" => ChangeManifest(DeliveryManifest().Manifest, "missing definition").Write(),
            "unknown element" => ChangeManifest(DeliveryManifest().Manifest, "unknown element").Write(),
            "wrong definition shape" => ChangeManifest(DeliveryManifest().Manifest, "wrong definition shape").Write(),
            "version 1 with definitions" => (manifest with { Definitions = [] }).Write(),
            _ => manifest.Write()
        };
        var path = failure switch
        {
            "absolute path" => $"/Shipping/{Project}",
            "drive path" => $"C:/Shipping/{Project}",
            "backslash" => $"..\\Shipping\\{Project}",
            "traversal" => $"Shipping/../{Project}",
            "MSBuild expression" => $"$(Shipping)/{Project}",
            "wrong project" => "../Shipping/Other.csproj",
            _ => ProjectPath
        };

        var result = PlanImport(path, text);
        result.Success.ShouldBeFalse();
        Assert.Empty(result.Artifacts);
        result.Diagnostics.Single().Code.ShouldEqual("STAGE-PLAN-035");
    }

    [Fact]
    void should_refuse_a_profile_with_a_property_that_has_no_valid_generated_name()
    {
        var manifest = Manifest("Uuid");
        var contract = manifest.Events.Single();
        var property = contract.Properties.Single() with { Name = "_\u0301x" };
        var reference = new OriginContractsReference(ProjectPath, manifest with { Events = [contract with { Shape = OriginContractsManifest.Shape([property]), Properties = [property] }] });
        var profile = CratisRendering.CreateProfile("Contracts", new CratisRenderingOptions("Contracts", "Contracts"));
        var input = ArtifactRenderInput.Create(OriginContractsInput.Name, "1", [.. JsonSerializer.SerializeToUtf8Bytes(new[] { reference }, OriginContractsManifest.StrictJson)]);

        OriginContractsInput.TryRead(ArtifactRenderProfile.Create(profile.Target, profile.TargetVersion, profile.Renderer, profile.RendererVersion, [.. profile.Inputs, input]), out _).ShouldBeFalse();
    }

    [Fact]
    void should_refuse_an_imported_event_as_a_reaction_trigger()
    {
        var reaction = new SemanticReaction(SemanticId.Create(SemanticKind.Reaction, "imported-trigger"), "NotifyCustomer", [new(SemanticReactionTriggerKind.Event) { Source = ForeignEvent().Id }]);

        RefusedUse(_model, slice => slice with { Reactions = [reaction] }).ShouldContain("trigger of reaction 'NotifyCustomer'");
    }

    [Fact]
    void should_refuse_an_imported_event_in_a_state_machine_transition()
    {
        var order = new SemanticReadModel(SemanticId.Create(SemanticKind.ReadModel, "order"), "Order", [new(SemanticId.Create(SemanticKind.Property, "order-id"), "orderId", SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.Uuid), true)]);
        var machine = new SemanticStateMachine("OrderLifecycle", order.Id, [new("Packed", true, false, []), new("Shipped", false, true, [])], [new("Packed", ForeignEvent().Id, null, "Shipped")]);
        var application = Transform(_model, slice => slice.Name == "TrackShipments" ? slice with { ReadModels = [order] } : slice).Application;
        var model = ExecutableSemanticModel.Create(LanguageVersion.V36, SemanticVersion.V36, application with { StateMachines = [machine] });

        RefusedUse(model, slice => slice).ShouldContain("transition in state machine 'OrderLifecycle'");
    }

    [Theory]
    [InlineData("enum number", "carrier")]
    [InlineData("renamed enum member", "carrier")]
    [InlineData("extra enum member", "carrier")]
    [InlineData("missing property", "delivery.label")]
    [InlineData("nested primitive", "delivery.label")]
    [InlineData("element type", "labels[]")]
    [InlineData("single value", "labels")]
    [InlineData("optional member", "delivery.label")]
    public void should_refuse_incompatible_shared_shapes(string mismatch, string path)
    {
        var (origin, model) = DeliveryManifest();
        var result = PlanImport(ProjectPath, ChangeManifest(origin, mismatch).Write(), model);

        result.Success.ShouldBeFalse();
        Assert.Empty(result.Artifacts);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "STAGE-IMPORT-001" && diagnostic.Artifact == ForeignEvent(model).Id &&
            diagnostic.Message.Contains(path, StringComparison.Ordinal));
    }

    [Fact]
    void should_refuse_two_origins_for_one_consumer_type()
    {
        var (first, consumer) = DeliveryManifest();
        var foreign = ForeignEvent(consumer);
        var other = foreign with
        {
            Id = SemanticId.Create(SemanticKind.EventContract, "shipment-received"),
            ContractId = EventContractId.Create(ApplicationIdentity.Create("warehouse"), "shipment-received"),
            Name = "ShipmentReceived",
            Origin = "warehouse",
            Properties = [.. foreign.Properties.Select(property => property with { Id = SemanticId.Create(SemanticKind.Property, $"received-{property.Name}") })]
        };
        var model = Transform(consumer, slice => slice.Events.Any(contract => contract.Id == foreign.Id) ? slice with { Events = slice.Events.Add(other) } : slice);
        var contract = first.Events.Single();
        var otherProperties = contract.Properties.Select(ToWarehouse).ToArray();
        var second = first with
        {
            EventStore = "warehouse",
            Project = "Warehouse.Events.Contracts.csproj",
            Types = [.. first.Types.Select(type => type.Replace("Shipping.", "Warehouse.", StringComparison.Ordinal))],
            Events = [new("ShipmentReceived", contract.Generation, "Warehouse.Orders.ShipmentReceived", OriginContractsManifest.Shape([.. otherProperties]), [.. otherProperties])],
            Definitions = [.. first.Definitions.Select(definition => OriginContractDefinition.Create(
                definition.Type.Replace("Shipping.", "Warehouse.", StringComparison.Ordinal), definition.Kind, definition.Members, [.. definition.Properties.Select(ToWarehouse)]))]
        };
        var result = CratisRendering.PlanFrom(
            new LoadedSemanticModel(model, SemanticExecutionPlan.Compile(model).Plan),
            new([PlanSelectionEntry.Module(model.Application.Modules.Single().Name)]),
            new(model.Application.Name, "Contracts", "Contracts") { OriginContracts = [new(ProjectPath, first.Write()), new("../../Warehouse/Warehouse.Events.Contracts.csproj", second.Write())] });

        Assert.Empty(result.Artifacts);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "STAGE-IMPORT-001" &&
            diagnostic.Message.Contains("Shipping.Common.CarrierKind", StringComparison.Ordinal) && diagnostic.Message.Contains("Warehouse.Common.CarrierKind", StringComparison.Ordinal));

        static OriginContractProperty ToWarehouse(OriginContractProperty property) => property with { Type = property.Type?.Replace("Shipping.", "Warehouse.", StringComparison.Ordinal) };
    }

    [Fact]
    void should_match_a_recursive_composite()
    {
        var (origin, model) = DeliveryManifest(recursive: true);
        var result = PlanImport(ProjectPath, origin.Write(), model);

        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
    }

    [Fact]
    void should_require_a_new_manifest_for_an_enum_from_version_one()
    {
        var (origin, model) = DeliveryManifest();
        var contract = origin.Events.Single();
        var carrier = contract.Properties.Single(property => property.Kind == "enum");
        var legacy = new OriginContractsManifest(1, origin.EventStore, origin.Project, origin.Types, [contract with { Properties = [carrier], Shape = OriginContractsManifest.Shape([carrier]) }]);
        var result = PlanImport(ProjectPath, legacy.Write(), model);

        Assert.Empty(result.Artifacts);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "STAGE-IMPORT-001" && diagnostic.Artifact == ForeignEvent(model).Id &&
            diagnostic.Message.Contains("carrier", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("command")]
    [InlineData("read model")]
    [InlineData("reducer")]
    public async Task should_refuse_uses_outside_the_selected_slice(string construct)
    {
        var (origin, consumer) = DeliveryManifest();
        var unrelated = await when_rendering_a_pure_reducer.Load(when_rendering_a_pure_reducer.Source);
        var foreign = ForeignEvent(consumer);
        var carrier = foreign.Properties.Single(property => property.Name == "carrier");
        var delivery = foreign.Properties.Single(property => property.Name == "delivery");
        var collection = NewProperty(delivery with { Type = delivery.Type with { IsCollection = true } });
        var slices = unrelated.Model.Application.Modules.Single().Features.Single().Slices;
        var affected = construct switch
        {
            "command" => slices.SelectMany(slice => slice.Commands).Single().Id,
            "read model" => slices.SelectMany(slice => slice.ReadModels).Single().Id,
            _ => foreign.Id
        };
        var changed = TransformSlices(unrelated.Model.Application, slice => construct switch
        {
            "command" => slice with { Commands = [.. slice.Commands.Select(command => command with { Properties = command.Properties.Add(NewProperty(carrier)) })] },
            "read model" => slice with { ReadModels = [.. slice.ReadModels.Select(model => model with { Properties = model.Properties.Add(collection) })] },
            _ => slice with
            {
                Reducers = [.. slice.Reducers.Select(reducer => reducer with
                {
                    Transitions = [.. reducer.Transitions.Select(transition => transition with { EventContract = foreign.Id })]
                })]
            }
        });
        var model = ExecutableSemanticModel.Create(consumer.LanguageVersion, consumer.SemanticVersion, consumer.Application with
        {
            Modules = [.. consumer.Application.Modules, .. changed.Modules]
        });
        var plan = PlanSelected(origin, new(model, SemanticExecutionPlan.Compile(model).Plan));

        Assert.Empty(plan.Artifacts);
        plan.Diagnostics.Single(diagnostic => diagnostic.Code == "STAGE-IMPORT-001").Artifact.ShouldEqual(affected);
    }

    [Theory]
    [InlineData("// CarrierKind", true)]
    [InlineData("_ = nameof(CarrierKind);", false)]
    public async Task should_only_refuse_an_imported_type_identifier_in_an_unrelated_body(string line, bool allowed)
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
        var origin = DeliveryManifest().Manifest;
        var reducer = when_rendering_a_pure_reducer.Source.Replace("return new Total", $"{line}\n          return new Total", StringComparison.Ordinal);

        // Load both modules in one compilation so the reducer descriptors identify the rendered model revision.
        var loaded = await when_rendering_a_pure_reducer.Load($"{consumer}\n{reducer}");
        var plan = PlanSelected(origin, loaded, application: true);

        if (allowed)
        {
            Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        }
        else
        {
            Assert.Empty(plan.Artifacts);
            Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-IMPORT-001" &&
                diagnostic.Artifact == loaded.ImplementationRequirements.Single().Source.SemanticId);
        }
    }

    static SemanticProperty NewProperty(SemanticProperty property) =>
        property with { Id = SemanticId.Create(SemanticKind.Property, $"unrelated-{property.Name}") };

    static OriginContractsManifest ChangeManifest(OriginContractsManifest manifest, string mismatch)
    {
        var contract = manifest.Events.Single();
        var enumDefinition = manifest.Definitions.Single(definition => definition.Kind == "enum");
        var composite = manifest.Definitions.Single(definition => definition.Kind == "composite");
        var members = enumDefinition.Members;
        var properties = composite.Properties;
        var field = properties.Single(property => property.Name == "label");
        var labels = contract.Properties.Single(property => property.Name == "labels");
        var payload = contract.Properties;
        switch (mismatch)
        {
            case "enum number":
                members = members.SetItem(0, members[0] with { Value = 2 });
                break;
            case "renamed enum member":
                members = members.SetItem(0, members[0] with { Name = "Air" });
                break;
            case "extra enum member":
                members = members.Add(new("Air", 2));
                break;
            case "missing property":
                properties = properties.Remove(field);
                break;
            case "nested primitive":
                properties = properties.Replace(field, field with { Primitive = "Text" });
                break;
            case "element type":
                payload = payload.Replace(labels, labels with { Primitive = "Text" });
                break;
            case "single value":
                payload = payload.Replace(labels, new(labels.Name, "concept", labels.Primitive, labels.Type, labels.Optional));
                break;
            case "optional member":
                properties = properties.Replace(field, field with { Optional = true });
                break;
            case "unknown element":
                payload = payload.Replace(labels, labels with { Element = "unknown" });
                break;
        }
        var enumeration = OriginContractDefinition.Create(enumDefinition.Type, "enum", members, []);
        var compositeDefinition = OriginContractDefinition.Create(composite.Type, "composite", [], properties);
        return manifest with
        {
            Definitions = mismatch switch
            {
                "missing definition" => [compositeDefinition],
                "wrong definition shape" => [enumeration with { Shape = new string('0', 64) }, compositeDefinition],
                _ => [enumeration, compositeDefinition]
            },
            Events = [contract with { Properties = payload, Shape = OriginContractsManifest.Shape(payload) }]
        };
    }

    string RefusedUse(ExecutableSemanticModel model, Func<SemanticSlice, SemanticSlice> change)
    {
        var options = new CratisRenderingOptions("Contracts", "Contracts");
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(_model).Plan, CratisRendering.CreateProfile(model.Application.Name, options), new(ArtifactRenderScopeKind.Application, model.Application.Id));
        var context = new SemanticApplicationContext(request, options);
        var located = context.SelectedSlices().Single(candidate => candidate.Slice.Name == "TrackShipments");
        var imports = new Dictionary<SemanticId, OriginContractEvent> { [ForeignEvent().Id] = Manifest("Uuid").Events.Single() };

        var refusal = SemanticImportedEventUses.Refused(context, [located with { Slice = change(located.Slice) }], imports).Single();
        refusal.Code.ShouldEqual("STAGE-IMPORT-001");
        return refusal.Message;
    }

    (OriginContractsManifest Manifest, ExecutableSemanticModel Model) DeliveryManifest(bool recursive = false)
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
        var propertiesAtOrigin = contractManifest.Events.Single().Properties.AddRange(properties.Select(property => SemanticOriginContractsExport.Property(property, originContext)));
        var enumConcept = origin.Application.Concepts.Single(concept => concept.Name == "CarrierKind");
        var manifest = contractManifest with
        {
            Version = 2,
            Types = ["Shipping.Common.CarrierKind", "Shipping.Common.Delivery", "Shipping.Common.ShipmentOrderId"],
            Definitions = [OriginContractDefinition.Create("Shipping.Common.CarrierKind", "enum", [.. SemanticEnumMembers.Effective(enumConcept)], []),
                OriginContractDefinition.Create("Shipping.Common.Delivery", "composite", [], [.. delivery.Properties.Select(property => SemanticOriginContractsExport.Property(property, originContext))])],
            Events = [contractManifest.Events.Single() with { Properties = propertiesAtOrigin, Shape = OriginContractsManifest.Shape(propertiesAtOrigin) }]
        };
        return (manifest, model);
    }

    static ArtifactRenderPlan PlanSelected(OriginContractsManifest manifest, LoadedSemanticModel loaded, bool application = false)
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

    CratisPlanResult PlanImport(string path, string text, ExecutableSemanticModel? consumer = null)
    {
        var model = consumer ?? _model;
        return CratisRendering.PlanFrom(
            new LoadedSemanticModel(model, SemanticExecutionPlan.Compile(model).Plan),
            new([PlanSelectionEntry.Module(model.Application.Modules.Single().Name)]),
            new(model.Application.Name, "Contracts", "Contracts") { OriginContracts = [new(path, text)] });
    }

    SemanticEventContract ForeignEvent(ExecutableSemanticModel? consumer = null) =>
        (consumer ?? _model).Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Events).Single(contract => contract.Origin is not null);

    OriginContractsManifest Manifest(string originPrimitive)
    {
        var contract = ForeignEvent();
        var property = new OriginContractProperty(contract.Properties.Single(property => property.Name == "orderId").Name, "primitive", originPrimitive, null, false);
        return new(1, contract.Origin!, Project, [], [new(contract.StoredName ?? Identifiers.ToPascalCase(contract.Name), contract.Revision.Value, "Shipping.Orders.ShipmentDispatched", OriginContractsManifest.Shape([property]), [property])]);
    }
}
#endif
