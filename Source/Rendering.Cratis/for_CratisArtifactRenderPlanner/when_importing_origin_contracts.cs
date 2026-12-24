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

    [Fact]
    void should_refuse_a_plan_with_two_imports_for_one_event_store() => PlanImports(DuplicateStores()).Diagnostics.Single().Code.ShouldEqual("STAGE-PLAN-035");

    [Fact]
    void should_refuse_a_plan_with_too_many_imports() => PlanImports(TooManyStores()).Diagnostics.Single().Code.ShouldEqual("STAGE-PLAN-035");

    [Fact]
    void should_reject_two_imports_for_one_event_store_for_a_profile() => ProfileRefusal(DuplicateStores()).ShouldBeOfExactType<InvalidArtifactRenderContract>();

    [Fact]
    void should_reject_too_many_imports_for_a_profile() => ProfileRefusal(TooManyStores()).ShouldBeOfExactType<InvalidArtifactRenderContract>();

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

    static Exception? ProfileRefusal(ImmutableArray<OriginContractsImport> imports) =>
        Catch.Exception(() => CratisRendering.WithOriginContracts(CratisRendering.CreateProfile("Contracts", new CratisRenderingOptions("Contracts", "Contracts")), imports));

    ImmutableArray<OriginContractsImport> DuplicateStores() => [.. Enumerable.Repeat(new OriginContractsImport(ProjectPath, Manifest("Uuid").Write()), 2)];

    ImmutableArray<OriginContractsImport> TooManyStores() =>
        [.. Enumerable.Range(1, 17).Select(index => new OriginContractsImport(ProjectPath, (Manifest("Uuid") with { EventStore = $"Origin{index}" }).Write()))];

    CratisPlanResult PlanImport(string path, string text) => PlanImports([new(path, text)]);

    CratisPlanResult PlanImports(ImmutableArray<OriginContractsImport> imports) => CratisRendering.PlanFrom(
        new LoadedSemanticModel(_model, SemanticExecutionPlan.Compile(_model).Plan),
        new([PlanSelectionEntry.Module(_model.Application.Modules.Single().Name)]),
        new(_model.Application.Name, "Contracts", "Contracts") { OriginContracts = imports });

    SemanticEventContract ForeignEvent() =>
        _model.Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Events).Single(contract => contract.Origin is not null);

    OriginContractsManifest Manifest(string originPrimitive)
    {
        var contract = ForeignEvent();
        var property = new OriginContractProperty(contract.Properties.Single().Name, "primitive", originPrimitive, null, false);
        return new(1, contract.Origin!, Project, [], [new(contract.StoredName ?? Identifiers.ToPascalCase(contract.Name), contract.Revision.Value, "Shipping.Orders.ShipmentDispatched", OriginContractsManifest.Shape([property]), [property])]);
    }
}
#endif
