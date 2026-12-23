// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.EventSequences;
using Cratis.Chronicle.ProtectedValues;
using Cratis.Chronicle.Reactors;
using Cratis.Json;
using Cratis.Screenplay;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_capturing_an_event_from_imported_origin_contracts : given.a_translation_specification_application
{
    const string ContractsFolder = "Shipping.Events.Contracts";
    const string Project = $"{ContractsFolder}.csproj";
    const string ReferencePath = $"../Shipping & Fulfillment/{ContractsFolder}/{Project}";
    Type _local = null!;
    Type _reactor = null!;
    Type _imported = null!;
    Assembly _origin = null!;
    ArtifactRenderPlan _importing = null!;
    EventSequenceId _localSequence = null!;

    void Because()
    {
        Render(clientOnly: true);
        _local = Generated("TrackShipments", "ShipmentDispatched");
        _localSequence = Generated("TrackShipments", "ShipmentTracking").GetEventSequenceId();
        var (origin, reference, manifest, model) = CompileOrigin();
        _origin = origin;
        AddDeliveryToConsumer(model);
        var profile = CratisRendering.CreateProfile(_model.Application.Name, new CratisRenderingOptions("Contracts", "Contracts") { ServiceLayout = true });
        var withOrigin = CratisRendering.WithOriginContracts(profile, [new(ReferencePath, manifest)]);
        var execution = SemanticExecutionPlan.Compile(_model);
        execution.Success.ShouldBeTrue();
        _importing = new CratisArtifactRenderPlanner().Plan(new ArtifactRenderRequest(_model, execution.Plan, withOrigin, new(ArtifactRenderScopeKind.Application, _model.Application.Id)));
        _importing.Success.ShouldBeTrue();
        _importing.Artifacts.ShouldContain(artifact => Path.GetFileName(artifact.RelativePath) == "ShipmentTracking.cs");
        _assembly = RenderedOutput.Load(RenderedOutput.CreateCompilation(Backend(_importing)).AddReferences(reference), clientOnly: true, requireNoWarnings: true);
        _reactor = Generated("TrackShipments", "ShipmentTracking");
        _imported = _reactor.GetMethod("OnShipmentDispatched")!.GetParameters()[0].ParameterType;
    }

    internal static ExecutableSemanticModel OriginModel(bool includeScalarLabel = false)
    {
        var scalarLabel = includeScalarLabel ? "\n        label ShipmentOrderId" : string.Empty;
        var mapLabel = includeScalarLabel ? "\n          label = label" : string.Empty;
        var source = $"""
            concept ShipmentOrderId : Uuid
            concept CarrierKind : Enum
              rail = -1
              road = 90
            type Delivery
              label ShipmentOrderId
              carrier CarrierKind
              note String?
            module Shipping
              feature Dispatch
                slice StateChange Fulfill
                  event OrderFulfilled
                    carrier CarrierKind
                    delivery Delivery
                    carriers CarrierKind[]
                    labels ShipmentOrderId[]{scalarLabel}
                    extra String
                    orderId ShipmentOrderId
                  command FulfillOrder
                    shipmentId Uuid identifier
                    carrier CarrierKind
                    delivery Delivery
                    carriers CarrierKind[]
                    labels ShipmentOrderId[]{scalarLabel}
                    extra String
                    orderId ShipmentOrderId
                    produces OrderFulfilled
                      for shipmentId
                      carrier = carrier
                      delivery = delivery
                      carriers = carriers
                      labels = labels{mapLabel}
                      extra = extra
                      orderId = orderId
                slice Translate Publish
                  direction outbound
                  public event ShipmentDispatched
                    carrier CarrierKind
                    delivery Delivery
                    carriers CarrierKind[]
                    labels ShipmentOrderId[]{scalarLabel}
                    extra String
                    orderId ShipmentOrderId
                  projection ShipmentPublisher => ShipmentDispatched
                    from OrderFulfilled
                      carrier = carrier
                      delivery = delivery
                      carriers = carriers
                      labels = labels{mapLabel}
                      extra = extra
                      orderId = orderId
            """;
        const string application = "shipping";
        var syntax = new ScreenplayCompiler().Parse(source);
        syntax.Success.ShouldBeTrue();
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create(application));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("shipping"), "shipping", "shipping.play", source);
        var bound = new SemanticModelBinder().Bind(application, syntax.Value, SemanticDocumentSet.Create([document], catalog));
        bound.Success.ShouldBeTrue();
        return bound.Value.Model;
    }

    [Fact] void should_not_refuse_anything() => _importing.Refusals.ShouldBeEmpty();

    [Fact]
    void should_reference_the_origin_contracts_project()
    {
        var project = _importing.Artifacts.Single(artifact => artifact.RelativePath == "Source/Contracts/Contracts.csproj");
        XDocument.Parse(Text(project)).Descendants("ProjectReference").ShouldContain(element => (string?)element.Attribute("Include") == ReferencePath);
    }

    [Fact] void should_observe_the_event_type_of_the_origin() => _imported.Assembly.ShouldBeSame(_origin);
    [Fact] void should_not_declare_the_event_itself() => _assembly.GetTypes().ShouldNotContain(type => type.Name == _local.Name);
    [Fact] void should_keep_the_event_type_identity() => _imported.GetEventType().Id.ShouldEqual(_local.GetEventType().Id);
    [Fact] void should_keep_the_event_store() => _imported.GetEventStoreName().ShouldEqual(_local.GetEventStoreName());
    [Fact] void should_keep_the_inbox_sequence() => _reactor.GetEventSequenceId().ShouldEqual(_localSequence);
    [Fact] async Task should_run_the_generated_capture_specification() => await RunGenerated("when_receiving_a_shipment");

    [Theory]
    [InlineData("Label", false)]
    [InlineData("Labels", true)]
    public void should_keep_the_consumers_protected_concept(string member, bool collection)
    {
        var property = Generated("TrackShipments", "OrderDispatched").GetProperty(member)!;
        var concept = collection ? property.PropertyType.GenericTypeArguments.Single() : property.PropertyType;
        var marked = _assembly.GetTypes().Single(type => type.Name == "ProtectedTrackingLabel" && type.IsDefined(typeof(EncryptedAttribute), false));
        concept.ShouldBeSame(marked);
    }

    [Fact]
    void should_carry_the_origins_types_on_the_consumer_event()
    {
        var produced = Generated("TrackShipments", "OrderDispatched");
        var enumType = produced.GetProperty("Carrier")!.PropertyType;
        var compositeType = produced.GetProperty("Delivery")!.PropertyType;
        enumType.Assembly.ShouldBeSame(_origin);
        compositeType.Assembly.ShouldBeSame(_origin);
        compositeType.GetProperty("Carrier")!.PropertyType.ShouldBeSame(enumType);
        produced.GetProperty("Carriers")!.PropertyType.GenericTypeArguments.Single().ShouldBeSame(enumType);
        _assembly.GetTypes().ShouldNotContain(type => type.Name == enumType.Name || type.Name == compositeType.Name);
    }

    [Fact]
    void should_round_trip_a_nonzero_carrier_with_the_client_converter()
    {
        var parameters = _imported.GetConstructors().Single().GetParameters();
        var carrier = parameters.Single(parameter => parameter.Name == "Carrier");
        var argument = Enum.Parse(carrier.ParameterType, "Road");
        var fact = Activator.CreateInstance(_imported, [.. parameters.Select(parameter => parameter == carrier ? argument : null)]);
        var options = new JsonSerializerOptions();
        options.Converters.Add(new EnumConverterFactory());
        var decoded = JsonSerializer.Deserialize(JsonSerializer.Serialize(fact, _imported, options), _imported, options);

        Convert.ToInt32(argument, System.Globalization.CultureInfo.InvariantCulture).ShouldEqual(90);
        decoded.ShouldEqual(fact);
    }

    static (Assembly Assembly, MetadataReference Reference, string Manifest, ExecutableSemanticModel Model) CompileOrigin()
    {
        var model = OriginModel(includeScalarLabel: true);
        var execution = SemanticExecutionPlan.Compile(model);
        execution.Success.ShouldBeTrue();
        var plan = CratisRendering.Plan(model, execution.Plan, new(ArtifactRenderScopeKind.Application, model.Application.Id), new("Shipping", "Shipping"));
        plan.Success.ShouldBeTrue();
        var manifest = Text(plan.Artifacts.Single(artifact => artifact.RelativePath == $"{ContractsFolder}/{ContractsFolder}.json"));
        var project = XDocument.Parse(Text(plan.Artifacts.Single(artifact => artifact.RelativePath == $"{ContractsFolder}/{Project}")));
        var store = project.Descendants("_Parameter1").Single().Value;
        RenderedFile[] contracts = [.. Backend(plan).Where(file => file.RelativePath.StartsWith($"{ContractsFolder}/", StringComparison.Ordinal)),
            new("AssemblyInfo.cs", $"[assembly: global::Cratis.Chronicle.Events.EventStoreAttribute({CSharpCodeBuilder.StringLiteral(store)})]")];
        var compilation = RenderedOutput.CreateCompilation(contracts);
        using var image = new MemoryStream();
        var result = compilation.Emit(image);
        result.Success.ShouldBeTrue();
        result.Diagnostics.ShouldNotContain(diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning);
        image.Position = 0;
        return (AssemblyLoadContext.Default.LoadFromStream(image), MetadataReference.CreateFromImage(image.ToArray()), manifest, model);
    }

    void AddDeliveryToConsumer(ExecutableSemanticModel origin)
    {
        var delivery = origin.Application.Types.Single();
        var carrierType = origin.Application.Concepts.Single(concept => concept.Name == "CarrierKind");
        var originLabelType = origin.Application.Concepts.Single(concept => concept.Name == "ShipmentOrderId");
        var localLabel = originLabelType with { Name = "TrackingLabel" };
        var protectedLabel = originLabelType with
        {
            Id = SemanticId.Create(SemanticKind.Concept, "ProtectedTrackingLabel"),
            Name = "ProtectedTrackingLabel",
            Compliance = new(null, new())
        };
        var types = origin.Application.Types.Select(type => type with { Properties = [.. type.Properties.Where(property => property.Name != "note")] });
        var exported = origin.Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Events)
            .Single(contract => contract.Name == "ShipmentDispatched");
        var imported = exported.Properties.Where(property => property.Name is not ("orderId" or "extra"))
            .Select(property => string.Equals(property.Name, "label", StringComparison.Ordinal) || string.Equals(property.Name, "labels", StringComparison.Ordinal) ? property with { Type = property.Type with { Target = protectedLabel.Id } } : property)
            .ToImmutableArray();
        var carrier = SemanticValue.Text("road");
        var values = new Dictionary<string, SemanticValue>(StringComparer.Ordinal)
        {
            ["carrier"] = carrier,
            ["delivery"] = SemanticValue.Composite([new(delivery.Properties[0].Id, _orderId), new(delivery.Properties[1].Id, carrier)]),
            ["carriers"] = SemanticValue.Array([carrier, SemanticValue.Text("rail")]),
            ["label"] = _orderId,
            ["labels"] = SemanticValue.Array([_orderId])
        };
        var application = TransformSlices(_model.Application, slice =>
        {
            if (slice.Name != "TrackShipments") return slice;
            var capture = slice.Captures.Single();
            var append = capture.Appends.Single();
            var produced = imported.Select(property => property with
            {
                Id = SemanticId.Create(SemanticKind.Property, $"local-dispatch-{property.Name}")
            }).ToImmutableArray();
            return slice with
            {
                Events = [.. slice.Events.Select(contract => contract with { Properties = contract.Properties.AddRange(contract.Origin is not null ? imported : produced) })],
                Captures = [capture with { Appends = [append with
                {
                    Mappings = append.Mappings.AddRange(produced.Select(property => append.Mappings.Single() with { TargetProperty = property.Id, Field = property.Name }))
                }] }],
                Specifications = [.. slice.Specifications.Select(spec => spec with
                {
                    WhenAppended = spec.WhenAppended! with { Values = spec.WhenAppended!.Values.AddRange(imported.Select(property => new SemanticPropertyValue(property.Id, values[property.Name]))) },
                    ThenEvents = [.. spec.ThenEvents.Select(expected => expected with
                    {
                        Values = expected.Values.AddRange(produced.Select(property => new SemanticPropertyValue(property.Id, values[property.Name])))
                    })]
                })]
            };
        });
        _model = ExecutableSemanticModel.Create(LanguageVersion.V13, SemanticVersion.V13, application with
        {
            Concepts = [.. application.Concepts, carrierType, localLabel, protectedLabel],
            Types = [.. application.Types, .. types]
        });
    }

    static IEnumerable<RenderedFile> Backend(ArtifactRenderPlan plan) => plan.Artifacts
        .Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && Path.GetFileName(artifact.RelativePath) != "Program.cs")
        .Select(artifact => new RenderedFile(artifact.RelativePath, Text(artifact)));

    static string Text(PlannedArtifact artifact) => Encoding.UTF8.GetString(artifact.Bytes.AsSpan());
}
#endif
