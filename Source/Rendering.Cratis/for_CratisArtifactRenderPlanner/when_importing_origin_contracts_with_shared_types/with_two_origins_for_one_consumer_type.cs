// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_shared_types;

public class with_two_origins_for_one_consumer_type : given.origin_contract_imports
{
    LoadedSemanticModel _loaded = null!;
    PlanSelection _selection = null!;
    CratisPlanOptions _options = null!;
    CratisPlanResult _result = null!;

    void Establish()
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
        _loaded = new(model, SemanticExecutionPlan.Compile(model).Plan);
        _selection = new([PlanSelectionEntry.Module(model.Application.Modules.Single().Name)]);
        _options = new(model.Application.Name, "Contracts", "Contracts")
        {
            OriginContracts = [new(ProjectPath, first.Write()), new("../../Warehouse/Warehouse.Events.Contracts.csproj", second.Write())]
        };
    }

    void Because() => _result = CratisRendering.PlanFrom(_loaded, _selection, _options);

    [Fact] void should_emit_no_artifacts() => _result.Artifacts.ShouldBeEmpty();
    [Fact]
    void should_report_both_origin_types_in_the_conflict() =>
        _result.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "STAGE-IMPORT-001" &&
            diagnostic.Message.Contains("Shipping.Common.CarrierKind", StringComparison.Ordinal) && diagnostic.Message.Contains("Warehouse.Common.CarrierKind", StringComparison.Ordinal));

    static OriginContractProperty ToWarehouse(OriginContractProperty property) => property with { Type = property.Type?.Replace("Shipping.", "Warehouse.", StringComparison.Ordinal) };
}
#endif
