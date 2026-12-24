// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections.Immutable;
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
            "unknown version" => (manifest with { Version = 4 }).Write(),
            "duplicate member" => manifest.Write().Insert(1, "\"version\":1,"),
            "unknown member" => manifest.Write().Insert(1, "\"extra\":1,"),
            "invalid CLR name" => (manifest with { Events = [contract with { Type = "Shipping.Class;" }] }).Write(),
            "wrong shape" => (manifest with { Events = [contract with { Shape = new string('0', 64) }] }).Write(),
            "size limit" => new string(' ', (1024 * 1024) + 1),
            "event limit" => (manifest with { Events = [.. Enumerable.Range(0, 4097).Select(index => new OriginContractEvent($"E{index}", 1, $"Shipping.E{index}", OriginContractsManifest.Shape([]), []))] }).Write(),
            "missing definitions" => (manifest with { Version = 2 }).Write(),
            "missing definition" => ChangeManifest(DeliveryManifest(), "missing definition").Write(),
            "unknown element" => ChangeManifest(DeliveryManifest(), "unknown element").Write(),
            "wrong definition shape" => ChangeManifest(DeliveryManifest(), "wrong definition shape").Write(),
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

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void should_reject_markings_in_a_legacy_manifest(int version)
    {
        var manifest = version == 1 ? Manifest("Uuid") : DeliveryManifest();

        RefuseMarkings(WithMarking(manifest, []).Write());
    }

    [Theory]
    [InlineData("all missing")]
    [InlineData("missing event property")]
    [InlineData("missing composite member")]
    [InlineData("unknown marking")]
    [InlineData("repeated marking")]
    [InlineData("null array")]
    [InlineData("null item")]
    public void should_reject_a_version_three_manifest_with_invalid_markings(string failure)
    {
        const string unknownMarking = "not-a-standard-marking";
        var manifest = DeliveryManifest(includeMarkings: failure != "all missing") with { Version = 3 };
        var text = failure switch
        {
            "all missing" => manifest.Write(),
            "missing event property" => WithMarking(manifest, default).Write(),
            "missing composite member" => ChangeManifest(manifest, "missing composite marking").Write(),
            "unknown marking" => WithMarking(manifest, [unknownMarking]).Write(),
            "repeated marking" => WithMarking(manifest, ["personal", "personal"]).Write(),
            "null array" => manifest.Write().Replace("\"compliance\": []", "\"compliance\": null", StringComparison.Ordinal),
            "null item" => WithMarking(manifest, [null!]).Write(),
            _ => throw new ArgumentOutOfRangeException(nameof(failure))
        };

        var diagnostic = RefuseMarkings(text);
        Assert.False(diagnostic.Message.Contains(unknownMarking, StringComparison.Ordinal));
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
        var origin = DeliveryManifest();
        var result = PlanImport(ProjectPath, ChangeManifest(origin, mismatch).Write());

        result.Success.ShouldBeFalse();
        Assert.Empty(result.Artifacts);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "STAGE-IMPORT-001" && diagnostic.Artifact == ForeignEvent().Id &&
            diagnostic.Message.Contains(path, StringComparison.Ordinal));
    }

    [Fact]
    void should_refuse_a_marked_origin_value_declared_as_a_primitive()
    {
        var origin = Manifest("Uuid") with { Version = 3, Definitions = [] };
        var result = PlanImport(ProjectPath, WithMarking(origin, ["personal"]).Write());

        Assert.False(result.Success);
        Assert.Empty(result.Artifacts);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "STAGE-IMPORT-001" && diagnostic.Artifact == ForeignEvent().Id &&
            diagnostic.Message.Contains("'orderId'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", "personal", true)]
    [InlineData("personal", "", false)]
    [InlineData("personal", "personal", true)]
    [InlineData("personal", "personal special:health", true)]
    [InlineData("personal special:health", "personal", false)]
    [InlineData("secret:namespace", "secret:subject", false)]
    public void should_require_the_origins_markings(string atOrigin, string here, bool allowed)
    {
        var origin = DeliveryManifest(includeMarkings: true);
        Mark("ShipmentOrderId", here);
        var labels = origin.Events.Single().Properties.Single(property => property.Name == "labels");
        var composite = origin.Definitions.Single(definition => definition.Kind == "composite");
        var member = composite.Properties.Single(property => property.Name == "label");
        ImmutableArray<string> markings = [.. atOrigin.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
        var payload = origin.Events.Single().Properties.Replace(labels, labels with { Compliance = markings });
        var result = PlanImport(ProjectPath, (origin with
        {
            Events = [origin.Events.Single() with { Properties = payload, Shape = OriginContractsManifest.Shape(payload) }],
            Definitions = origin.Definitions.Replace(composite, OriginContractDefinition.Create(composite.Type, "composite", [], composite.Properties.Replace(member, member with { Compliance = markings })))
        }).Write());

        Assert.Equal(allowed, result.Success);
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Code == "STAGE-IMPORT-002");
        if (allowed) return;
        Assert.Empty(result.Artifacts);
        foreach (var path in new[] { "'labels[]'", "'delivery.label'" })
        {
            Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "STAGE-IMPORT-001" && diagnostic.Artifact == ForeignEvent().Id &&
                diagnostic.Message.Contains(path, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void should_warn_once_and_import_a_manifest_without_markings(int version)
    {
        var manifest = version == 1 ? Manifest("Uuid") : DeliveryManifest();

        var result = PlanImport(ProjectPath, manifest.Write());

        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        Assert.Single(result.Diagnostics, diagnostic => diagnostic.Code == "STAGE-IMPORT-002" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Warning);
    }

    [Fact]
    void should_refuse_two_origins_for_one_consumer_type()
    {
        var first = DeliveryManifest();
        var foreign = ForeignEvent();
        var other = foreign with
        {
            Id = SemanticId.Create(SemanticKind.EventContract, "shipment-received"),
            Name = "ShipmentReceived",
            StoredName = "ShipmentReceived",
            Origin = "warehouse",
            Properties = [.. foreign.Properties.Select(property => property with { Id = SemanticId.Create(SemanticKind.Property, $"received-{property.Name}") })]
        };
        _model = Transform(_model, slice => slice.Events.Any(contract => contract.Id == foreign.Id) ? slice with { Events = slice.Events.Add(other) } : slice);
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
        var result = CratisRendering.PlanFrom(new LoadedSemanticModel(_model, SemanticExecutionPlan.Compile(_model).Plan),
            new([PlanSelectionEntry.Module(_model.Application.Modules.Single().Name)]),
            new(_model.Application.Name, "Contracts", "Contracts") { OriginContracts = [new(ProjectPath, first.Write()), new("../../Warehouse/Warehouse.Events.Contracts.csproj", second.Write())] });

        Assert.Empty(result.Artifacts);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "STAGE-IMPORT-001" &&
            diagnostic.Message.Contains("Shipping.Common.CarrierKind", StringComparison.Ordinal) && diagnostic.Message.Contains("Warehouse.Common.CarrierKind", StringComparison.Ordinal));

        static OriginContractProperty ToWarehouse(OriginContractProperty property) => property with { Type = property.Type?.Replace("Shipping.", "Warehouse.", StringComparison.Ordinal) };
    }

    [Fact]
    void should_match_a_recursive_composite()
    {
        var origin = DeliveryManifest(recursive: true);
        var result = PlanImport(ProjectPath, origin.Write());

        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
    }

    [Fact]
    void should_require_a_new_manifest_for_an_enum_from_version_one()
    {
        var origin = DeliveryManifest();
        var contract = origin.Events.Single();
        var carrier = contract.Properties.Single(property => property.Kind == "enum");
        var legacy = new OriginContractsManifest(1, origin.EventStore, origin.Project, origin.Types,
            [contract with { Properties = [carrier], Shape = OriginContractsManifest.Shape([carrier]) }]);
        var result = PlanImport(ProjectPath, legacy.Write());

        Assert.Empty(result.Artifacts);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "STAGE-IMPORT-001" && diagnostic.Artifact == ForeignEvent().Id &&
            diagnostic.Message.Contains("carrier", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("command")]
    [InlineData("read model")]
    [InlineData("reducer")]
    public async Task should_refuse_uses_outside_the_selected_slice(string construct)
    {
        var origin = DeliveryManifest();
        var unrelated = await when_rendering_a_pure_reducer.Load(when_rendering_a_pure_reducer.Source);
        var foreign = ForeignEvent();
        var type = foreign.Properties.Single(property => property.Name == "carrier").Type;
        AddModule(unrelated.Model, slice => construct switch
        {
            "command" => slice with { Commands = [.. slice.Commands.Select(command => command with { Properties = command.Properties.Add(NewCarrier(type)) })] },
            "read model" => slice with { ReadModels = [.. slice.ReadModels.Select(model => model with { Properties = model.Properties.Add(NewCarrier(type)) })] },
            _ => slice with { Reducers = [.. slice.Reducers.Select(reducer => reducer with
            {
                Transitions = [.. reducer.Transitions.Select(transition => transition with { EventContract = foreign.Id })]
            })] }
        });
        var plan = PlanSelected(origin, unrelated);

        Assert.Empty(plan.Artifacts);
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-IMPORT-001");
    }

    [Theory]
    [InlineData("// CarrierKind", true)]
    [InlineData("_ = nameof(CarrierKind);", false)]
    public async Task should_only_refuse_an_imported_type_identifier_in_an_unrelated_body(string line, bool allowed)
    {
        var origin = DeliveryManifest();
        var source = when_rendering_a_pure_reducer.Source.Replace("return new Total", $"{line}\n          return new Total", StringComparison.Ordinal);
        var unrelated = await when_rendering_a_pure_reducer.Load(source);
        AddModule(unrelated.Model, slice => slice);
        var plan = PlanSelected(origin, unrelated, application: true);

        if (allowed) Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        else
        {
            Assert.Empty(plan.Artifacts);
            Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-IMPORT-001" &&
                diagnostic.Artifact == unrelated.ImplementationRequirements.Single().Source.SemanticId);
        }
    }

    CratisPlanDiagnostic RefuseMarkings(string text)
    {
        var result = PlanImport(ProjectPath, text);

        Assert.False(result.Success);
        Assert.Empty(result.Artifacts);
        return Assert.Single(result.Diagnostics, diagnostic => diagnostic.Code == "STAGE-PLAN-035");
    }

    static SemanticProperty NewCarrier(SemanticTypeReference type) => new(SemanticId.Create(SemanticKind.Property, "unrelated-carrier"), "carrier", type, false);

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
            case "missing composite marking":
                properties = properties.Replace(field, field with { Compliance = default });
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

    OriginContractsManifest DeliveryManifest(bool recursive = false, bool includeMarkings = false)
    {
        var origin = when_capturing_an_event_from_imported_origin_contracts.OriginModel();
        var delivery = origin.Application.Types.Single();
        var source = origin.Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Events)
            .Single(contract => contract.Name == "ShipmentDispatched");
        var properties = source.Properties.Where(property => property.Name != "orderId").ToArray();
        var foreign = ForeignEvent();
        _model = Transform(_model, slice => slice with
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
        _model = ExecutableSemanticModel.Create(origin.LanguageVersion, origin.SemanticVersion, _model.Application with
        {
            Concepts = [.. _model.Application.Concepts, .. origin.Application.Concepts],
            Types = [.. _model.Application.Types, delivery]
        });
        var options = new CratisRenderingOptions("Shipping", "Shipping");
        var originContext = new SemanticApplicationContext(new(origin, SemanticExecutionPlan.Compile(origin).Plan,
            CratisRendering.CreateProfile(origin.Application.Name, options), new(ArtifactRenderScopeKind.Application, origin.Application.Id)), options);
        var contractManifest = Manifest("Uuid");
        var scalar = contractManifest.Events.Single().Properties[0];
        if (includeMarkings) scalar = scalar with { Compliance = [] };
        ImmutableArray<OriginContractProperty> propertiesAtOrigin = [scalar, .. properties.Select(property => SemanticOriginContractsExport.Property(property, originContext, includeMarkings))];
        var enumConcept = origin.Application.Concepts.Single(concept => concept.Name == "CarrierKind");
        return contractManifest with
        {
            Version = includeMarkings ? 3 : 2,
            Types = ["Shipping.Common.CarrierKind", "Shipping.Common.Delivery", "Shipping.Common.ShipmentOrderId"],
            Definitions = [OriginContractDefinition.Create("Shipping.Common.CarrierKind", "enum", [.. SemanticEnumMembers.Effective(enumConcept)], []),
                OriginContractDefinition.Create("Shipping.Common.Delivery", "composite", [], [.. delivery.Properties.Select(property => SemanticOriginContractsExport.Property(property, originContext, includeMarkings))])],
            Events = [contractManifest.Events.Single() with { Properties = propertiesAtOrigin, Shape = OriginContractsManifest.Shape(propertiesAtOrigin) }]
        };
    }

    static OriginContractsManifest WithMarking(OriginContractsManifest manifest, ImmutableArray<string> markings)
    {
        var contract = manifest.Events.Single();
        var properties = contract.Properties.SetItem(0, contract.Properties[0] with { Compliance = markings });
        return manifest with { Events = [contract with { Properties = properties, Shape = OriginContractsManifest.Shape(properties) }] };
    }

    void Mark(string concept, string markings)
    {
        if (markings is "") return;
        var names = markings.Split(' ');
        var compliance = new SemanticConceptCompliance(
            names.Contains("personal") ? new(names.SingleOrDefault(name => name.StartsWith("special:", StringComparison.Ordinal))?["special:".Length..]) : null,
            names.Any(name => name.StartsWith("secret:", StringComparison.Ordinal)) ? new(null) : null);
        _model = ExecutableSemanticModel.Create(LanguageVersion.V36, SemanticVersion.V36, _model.Application with
        {
            Concepts = [.. _model.Application.Concepts.Select(candidate => candidate.Name == concept ? candidate with { Compliance = compliance } : candidate)]
        });
    }

    void AddModule(ExecutableSemanticModel model, Func<SemanticSlice, SemanticSlice> change) =>
        _model = ExecutableSemanticModel.Create(_model.LanguageVersion, _model.SemanticVersion, _model.Application with
        {
            Modules = [.. _model.Application.Modules, .. Transform(model, change).Application.Modules]
        });

    ArtifactRenderPlan PlanSelected(OriginContractsManifest manifest, LoadedSemanticModel bodies, bool application = false)
    {
        var profile = CratisRendering.CreateProfile(_model.Application.Name, new("Contracts", "Contracts"));
        var scope = application ? new ArtifactRenderScope(ArtifactRenderScopeKind.Application, _model.Application.Id) :
            new ArtifactRenderScope(ArtifactRenderScopeKind.Module, _model.Application.Modules[0].Id);
        return new CratisArtifactRenderPlanner().Plan(new ArtifactRenderRequest(_model, SemanticExecutionPlan.Compile(_model).Plan,
            CratisRendering.WithOriginContracts(profile, [new(ProjectPath, manifest.Write())]), scope)
        {
            ImplementationRequirements = bodies.ImplementationRequirements,
            ImplementationContents = bodies.ImplementationContents,
            TypedContextDescriptors = bodies.TypedContextDescriptors
        });
    }

    CratisPlanResult PlanImport(string path, string text) => CratisRendering.PlanFrom(
        new LoadedSemanticModel(_model, SemanticExecutionPlan.Compile(_model).Plan),
        new([PlanSelectionEntry.Module(_model.Application.Modules.Single().Name)]),
        new(_model.Application.Name, "Contracts", "Contracts") { OriginContracts = [new(path, text)] });

    SemanticEventContract ForeignEvent() =>
        _model.Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Events).Single(contract => contract.Origin is not null);

    OriginContractsManifest Manifest(string originPrimitive)
    {
        var contract = ForeignEvent();
        var property = new OriginContractProperty(contract.Properties.Single(property => property.Name == "orderId").Name, "primitive", originPrimitive, null, false);
        return new(1, contract.Origin!, Project, [], [new(contract.StoredName ?? Identifiers.ToPascalCase(contract.Name), contract.Revision.Value, "Shipping.Orders.ShipmentDispatched", OriginContractsManifest.Shape([property]), [property])]);
    }
}
#endif
