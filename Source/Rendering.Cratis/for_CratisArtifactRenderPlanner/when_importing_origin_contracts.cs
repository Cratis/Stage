// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_importing_origin_contracts : given.a_translation_application
{
    const string Project = "Shipping.Events.Contracts.csproj";
    const string ProjectPath = $"../../Shipping/{Project}";

    [Theory]
    [InlineData("Text", false)]
    [InlineData("Uuid", true)]
    public void should_refuse_a_mismatched_contract_or_a_compatible_import_not_yet_supported(string originPrimitive, bool compatible)
    {
        var result = PlanImport(ProjectPath, Manifest(originPrimitive).Write());
        var owner = compatible ? _model.Application.Id : ForeignEvent().Id;

        result.Success.ShouldBeFalse();
        result.Artifacts.ShouldBeEmpty();
        result.Diagnostics.Single(diagnostic => diagnostic.Code == "STAGE-IMPORT-001").Artifact.ShouldEqual(owner);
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
        result.Artifacts.ShouldBeEmpty();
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
        return new(1, contract.Origin!, Project, [],
            [new(contract.StoredName ?? Identifiers.ToPascalCase(contract.Name), contract.Revision.Value, "Shipping.Orders.ShipmentDispatched", OriginContractsManifest.Shape([property]), [property])]);
    }
}
#endif
