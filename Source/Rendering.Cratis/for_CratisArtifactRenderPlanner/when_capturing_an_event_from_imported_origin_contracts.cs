// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Xml.Linq;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.EventSequences;
using Cratis.Chronicle.Reactors;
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
        var (origin, reference, manifest) = CompileOrigin();
        _origin = origin;
        AddCarrierToConsumer();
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

    static (Assembly Assembly, MetadataReference Reference, string Manifest) CompileOrigin()
    {
        const string source = """
            concept ShipmentOrderId : Uuid
            module Shipping
              feature Dispatch
                slice StateChange Fulfill
                  event OrderFulfilled
                    carrier String
                    extra String
                    orderId ShipmentOrderId
                  command FulfillOrder
                    shipmentId Uuid identifier
                    carrier String
                    extra String
                    orderId ShipmentOrderId
                    produces OrderFulfilled
                      for shipmentId
                      carrier = carrier
                      extra = extra
                      orderId = orderId
                slice Translate Publish
                  direction outbound
                  public event ShipmentDispatched
                    carrier String
                    extra String
                    orderId ShipmentOrderId
                  projection ShipmentPublisher => ShipmentDispatched
                    from OrderFulfilled
                      carrier = carrier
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
        var model = bound.Value.Model;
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
        return (AssemblyLoadContext.Default.LoadFromStream(image), MetadataReference.CreateFromImage(image.ToArray()), manifest);
    }

    void AddCarrierToConsumer()
    {
        var foreign = _model.Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Events).Single(contract => contract.Origin is not null);
        var carrier = new SemanticProperty(SemanticId.Create(SemanticKind.Property, "imported-shipment-carrier"), "carrier", SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.Text), false);
        _model = Transform(_model, slice => slice.Name != "TrackShipments" ? slice : slice with
        {
            Events = [.. slice.Events.Select(contract => contract.Id == foreign.Id ? contract with { Properties = contract.Properties.Add(carrier) } : contract)],
            Specifications = [.. slice.Specifications.Select(spec => spec.WhenAppended is { } append ? spec with
            {
                WhenAppended = append with { Values = append.Values.Add(new(carrier.Id, new SemanticTextValue("DHL"))) }
            } : spec)]
        });
    }

    static IEnumerable<RenderedFile> Backend(ArtifactRenderPlan plan) => plan.Artifacts
        .Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && Path.GetFileName(artifact.RelativePath) != "Program.cs")
        .Select(artifact => new RenderedFile(artifact.RelativePath, Text(artifact)));

    static string Text(PlannedArtifact artifact) => Encoding.UTF8.GetString(artifact.Bytes.AsSpan());
}
#endif
