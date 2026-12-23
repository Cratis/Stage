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
        Assert.True(execution.Success, string.Join(Environment.NewLine, execution.Issues.Select(issue => issue.Details)));
        _importing = new CratisArtifactRenderPlanner().Plan(new ArtifactRenderRequest(_model, execution.Plan, withOrigin, new(ArtifactRenderScopeKind.Application, _model.Application.Id)));
        Assert.True(_importing.Success, string.Join(Environment.NewLine, _importing.Diagnostics));
        Assert.True(
            _importing.Artifacts.Any(artifact => Path.GetFileName(artifact.RelativePath) == "ShipmentTracking.cs"),
            string.Join(Environment.NewLine, _importing.Diagnostics.Select(diagnostic => $"{diagnostic}").Concat(_importing.Degradations.Select(degradation => $"{degradation}")).Concat(_importing.Artifacts.Select(artifact => artifact.RelativePath))));
        _assembly = RenderedOutput.Load(RenderedOutput.CreateCompilation(Backend(_importing)).AddReferences(reference), clientOnly: true, requireNoWarnings: true);
        _reactor = Generated("TrackShipments", "ShipmentTracking");
        _imported = _reactor.GetMethod("OnShipmentDispatched")!.GetParameters()[0].ParameterType;
    }

    internal static ExecutableSemanticModel OriginModel()
    {
        const string source = """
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
                    labels ShipmentOrderId[]
                    extra String
                    orderId ShipmentOrderId
                  command FulfillOrder
                    shipmentId Uuid identifier
                    carrier CarrierKind
                    delivery Delivery
                    carriers CarrierKind[]
                    labels ShipmentOrderId[]
                    extra String
                    orderId ShipmentOrderId
                    produces OrderFulfilled
                      for shipmentId
                      carrier = carrier
                      delivery = delivery
                      carriers = carriers
                      labels = labels
                      extra = extra
                      orderId = orderId
                slice Translate Publish
                  direction outbound
                  public event ShipmentDispatched
                    carrier CarrierKind
                    delivery Delivery
                    carriers CarrierKind[]
                    labels ShipmentOrderId[]
                    extra String
                    orderId ShipmentOrderId
                  projection ShipmentPublisher => ShipmentDispatched
                    from OrderFulfilled
                      carrier = carrier
                      delivery = delivery
                      carriers = carriers
                      labels = labels
                      extra = extra
                      orderId = orderId
            """;
        const string application = "shipping";
        var syntax = new ScreenplayCompiler().Parse(source);
        Assert.True(syntax.Success, string.Join(Environment.NewLine, syntax.Diagnostics));
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create(application));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("shipping"), "shipping", "shipping.play", source);
        var bound = new SemanticModelBinder().Bind(application, syntax.Value, SemanticDocumentSet.Create([document], catalog));
        Assert.True(bound.Success, string.Join(Environment.NewLine, bound.Diagnostics));
        return bound.Value.Model;
    }

    [Fact] void should_not_refuse_anything() => Assert.Empty(_importing.Refusals);

    [Fact]
    void should_reference_the_origin_contracts_project()
    {
        var project = _importing.Artifacts.Single(artifact => artifact.RelativePath == "Source/Contracts/Contracts.csproj");
        Assert.Contains(XDocument.Parse(Text(project)).Descendants("ProjectReference"), element => (string?)element.Attribute("Include") == ReferencePath);
    }

    [Fact] void should_observe_the_event_type_of_the_origin() => Assert.Same(_origin, _imported.Assembly);
    [Fact] void should_not_declare_the_event_itself() => Assert.DoesNotContain(_assembly.GetTypes(), type => type.Name == _local.Name);
    [Fact] void should_keep_the_event_type_identity() => Assert.Equal(_local.GetEventType().Id, _imported.GetEventType().Id);
    [Fact] void should_keep_the_event_store() => Assert.Equal(_local.GetEventStoreName(), _imported.GetEventStoreName());
    [Fact] void should_keep_the_inbox_sequence() => Assert.Equal(_localSequence, _reactor.GetEventSequenceId());
    [Fact] async Task should_run_the_generated_capture_specification() => await RunGenerated("when_receiving_a_shipment");

    [Fact]
    void should_carry_the_origins_types_on_the_consumer_event()
    {
        var produced = Generated("TrackShipments", "OrderDispatched");
        var enumType = produced.GetProperty("Carrier")!.PropertyType;
        var compositeType = produced.GetProperty("Delivery")!.PropertyType;
        Assert.Same(_origin, enumType.Assembly);
        Assert.Same(_origin, compositeType.Assembly);
        Assert.Same(enumType, compositeType.GetProperty("Carrier")!.PropertyType);
        Assert.Same(enumType, produced.GetProperty("Carriers")!.PropertyType.GenericTypeArguments.Single());
        Assert.DoesNotContain(_assembly.GetTypes(), type => type.Name == enumType.Name || type.Name == compositeType.Name);
    }

    [Fact]
    void should_round_trip_a_nonzero_carrier_with_the_client_converter()
    {
        var parameters = _imported.GetConstructors().Single().GetParameters();
        var carrier = parameters.Single(parameter => parameter.Name == "Carrier");
        var argument = Enum.Parse(carrier.ParameterType, "Road");
        var fact = Activator.CreateInstance(_imported, parameters.Select(parameter => parameter == carrier ? argument : null).ToArray());
        var options = new JsonSerializerOptions();
        options.Converters.Add(new EnumConverterFactory());
        var decoded = JsonSerializer.Deserialize(JsonSerializer.Serialize(fact, _imported, options), _imported, options);

        Assert.Equal(90, Convert.ToInt32(argument, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(fact, decoded);
    }

    static (Assembly Assembly, MetadataReference Reference, string Manifest, ExecutableSemanticModel Model) CompileOrigin()
    {
        var model = OriginModel();
        var execution = SemanticExecutionPlan.Compile(model);
        Assert.True(execution.Success, string.Join(Environment.NewLine, execution.Issues.Select(issue => issue.Details)));
        var plan = CratisRendering.Plan(model, execution.Plan, new(ArtifactRenderScopeKind.Application, model.Application.Id), new("Shipping", "Shipping"));
        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        var manifest = Text(plan.Artifacts.Single(artifact => artifact.RelativePath == $"{ContractsFolder}/{ContractsFolder}.json"));
        var project = XDocument.Parse(Text(plan.Artifacts.Single(artifact => artifact.RelativePath == $"{ContractsFolder}/{Project}")));
        var store = project.Descendants("_Parameter1").Single().Value;
        RenderedFile[] contracts = [.. Backend(plan).Where(file => file.RelativePath.StartsWith($"{ContractsFolder}/", StringComparison.Ordinal)),
            new("AssemblyInfo.cs", $"[assembly: global::Cratis.Chronicle.Events.EventStoreAttribute({CSharpCodeBuilder.StringLiteral(store)})]")];
        var compilation = RenderedOutput.CreateCompilation(contracts);
        using var image = new MemoryStream();
        var result = compilation.Emit(image);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning);
        image.Position = 0;
        return (AssemblyLoadContext.Default.LoadFromStream(image), MetadataReference.CreateFromImage(image.ToArray()), manifest, model);
    }

    void AddDeliveryToConsumer(ExecutableSemanticModel origin)
    {
        var delivery = origin.Application.Types.Single();
        var carrierType = origin.Application.Concepts.Single(concept => concept.Name == "CarrierKind");
        var originLabelType = origin.Application.Concepts.Single(concept => concept.Name == "ShipmentOrderId");
        var localLabel = originLabelType with { Name = "TrackingLabel" };
        var types = origin.Application.Types.Select(type => type with { Properties = [.. type.Properties.Where(property => property.Name != "note")] });
        var exported = origin.Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Events)
            .Single(contract => contract.Name == "ShipmentDispatched");
        var imported = exported.Properties.Where(property => property.Name is not ("orderId" or "extra")).ToImmutableArray();
        var carrier = SemanticValue.Text("road");
        var values = new Dictionary<string, SemanticValue>(StringComparer.Ordinal)
        {
            ["carrier"] = carrier,
            ["delivery"] = SemanticValue.Composite([new(delivery.Properties[0].Id, _orderId), new(delivery.Properties[1].Id, carrier)]),
            ["carriers"] = SemanticValue.Array([carrier, SemanticValue.Text("rail")]),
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
        _model = ExecutableSemanticModel.Create(origin.LanguageVersion, origin.SemanticVersion, application with
        {
            Concepts = [.. application.Concepts, carrierType, localLabel],
            Types = [.. application.Types, .. types]
        });
    }

    static IEnumerable<RenderedFile> Backend(ArtifactRenderPlan plan) => plan.Artifacts
        .Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && Path.GetFileName(artifact.RelativePath) != "Program.cs")
        .Select(artifact => new RenderedFile(artifact.RelativePath, Text(artifact)));

    static string Text(PlannedArtifact artifact) => Encoding.UTF8.GetString(artifact.Bytes.AsSpan());
}
#endif
