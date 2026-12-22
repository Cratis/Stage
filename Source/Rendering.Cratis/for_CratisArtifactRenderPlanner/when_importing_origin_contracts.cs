// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Xml.Linq;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.Reactors;
using Cratis.Screenplay;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Realization;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Microsoft.CodeAnalysis;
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
    async Task should_run_the_capture_against_a_separately_compiled_origin_contract()
    {
        Render(clientOnly: true);
        var local = Generated("TrackShipments", "ShipmentDispatched");
        var localSequence = Generated("TrackShipments", "ShipmentTracking").GetEventSequenceId();
        var (origin, reference, manifest) = CompileOrigin();
        const string referencePath = $"../Shipping & Fulfillment/{ContractsFolder}/{Project}";
        AddCarrierToConsumer();
        var options = new CratisRenderingOptions("Contracts", "Contracts") { ServiceLayout = true };
        var profile = CratisRendering.CreateProfile(_model.Application.Name, options);
        Assert.True(OriginContractsInput.TryWith(profile, [new(referencePath, manifest)], out var withOrigin));
        var execution = SemanticExecutionPlan.Compile(_model);
        Assert.True(execution.Success, string.Join(Environment.NewLine, execution.Issues.Select(issue => issue.Details)));
        var request = new ArtifactRenderRequest(_model, execution.Plan, withOrigin, new(ArtifactRenderScopeKind.Application, _model.Application.Id));
        var plan = new CratisArtifactRenderPlanner().Plan(request);
        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        Assert.Empty(plan.Refusals);

        var project = plan.Artifacts.Single(artifact => artifact.RelativePath == "Source/Contracts/Contracts.csproj");
        var xml = XDocument.Parse(Encoding.UTF8.GetString(project.Bytes.AsSpan()));
        Assert.Contains(xml.Descendants("ProjectReference"), element => (string?)element.Attribute("Include") == referencePath);
        var sources = Backend(plan);
        _assembly = RenderedOutput.Load(RenderedOutput.CreateCompilation(sources).AddReferences(reference), clientOnly: true, requireNoWarnings: true);
        var reactor = Generated("TrackShipments", "ShipmentTracking");
        var imported = reactor.GetMethod("OnShipmentDispatched")!.GetParameters()[0].ParameterType;
        Assert.Same(origin, imported.Assembly);
        Assert.DoesNotContain(_assembly.GetTypes(), type => type.Name == local.Name);
        Assert.Equal(local.GetEventType().Id, imported.GetEventType().Id);
        Assert.Equal(local.GetEventStoreName(), imported.GetEventStoreName());
        Assert.Equal(localSequence, reactor.GetEventSequenceId());
        await RunGenerated("when_receiving_a_shipment");
    }

    [Theory]
    [InlineData("unknown version")]
    [InlineData("duplicate member")]
    [InlineData("unknown member")]
    [InlineData("invalid CLR name")]
    [InlineData("wrong shape")]
    [InlineData("size limit")]
    [InlineData("event limit")]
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
            "unknown version" => (manifest with { Version = 2 }).Write(),
            "duplicate member" => manifest.Write().Insert(1, "\"version\":1,"),
            "unknown member" => manifest.Write().Insert(1, "\"extra\":1,"),
            "invalid CLR name" => (manifest with { Events = [contract with { Type = "Shipping.Class;" }] }).Write(),
            "wrong shape" => (manifest with { Events = [contract with { Shape = new string('0', 64) }] }).Write(),
            "size limit" => new string(' ', (1024 * 1024) + 1),
            "event limit" => (manifest with { Events = [.. Enumerable.Range(0, 4097).Select(index => new OriginContractEvent($"E{index}", 1, $"Shipping.E{index}", OriginContractsManifest.Shape([]), []))] }).Write(),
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

    CratisPlanResult PlanImport(string path, string text) => CratisRendering.PlanFrom(
        new LoadedSemanticModel(_model, SemanticExecutionPlan.Compile(_model).Plan),
        new([PlanSelectionEntry.Module(_model.Application.Modules.Single().Name)]),
        new(_model.Application.Name, "Contracts", "Contracts") { OriginContracts = [new(path, text)] });

    SemanticEventContract ForeignEvent() =>
        _model.Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Events).Single(contract => contract.Origin is not null);

    OriginContractsManifest Manifest(string originPrimitive)
    {
        var contract = ForeignEvent();
        var property = new OriginContractProperty(contract.Properties.Single().Name, "primitive", originPrimitive, null, false);
        return new(1, contract.Origin!, Project, [], [new(contract.StoredName ?? Identifiers.ToPascalCase(contract.Name), contract.Revision.Value, "Shipping.Orders.ShipmentDispatched", OriginContractsManifest.Shape([property]), [property])]);
    }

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
        var foreign = ForeignEvent();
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
