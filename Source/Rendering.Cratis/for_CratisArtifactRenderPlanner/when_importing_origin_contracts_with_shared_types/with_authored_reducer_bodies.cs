// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_shared_types;

public class with_authored_reducer_bodies : given.origin_contract_imports
{
    const string Wrappers = "type Envelope\n  carrier CarrierKind\ntype ShipmentEnvelope\n  envelope Envelope\n";

    OriginContractsManifest _manifest = null!;
    LoadedSemanticModel _comment = null!;
    (string Type, LoadedSemanticModel Model)[] _identifiers = null!;
    ArtifactRenderPlan _commentPlan = null!;
    (string Type, LoadedSemanticModel Model, ArtifactRenderPlan Plan)[] _identifierPlans = null!;

    async Task Establish()
    {
        _manifest = DeliveryManifest().Manifest;
        _comment = await LoadWithReducer("// CarrierKind, Envelope, ShipmentEnvelope", Wrappers);
        _identifiers =
        [
            ("CarrierKind", await LoadWithReducer("_ = nameof(CarrierKind);", Wrappers)),
            ("Envelope", await LoadWithReducer("_ = new Envelope(new());", Wrappers)),
            ("ShipmentEnvelope", await LoadWithReducer("_ = new ShipmentEnvelope(new(new()));", Wrappers))
        ];
    }

    void Because()
    {
        _commentPlan = PlanSelected(_manifest, _comment, application: true);
        _identifierPlans = [.. _identifiers.Select(item => (item.Type, item.Model, PlanSelected(_manifest, item.Model, application: true)))];
    }

    [Fact] void should_allow_a_body_without_type_identifiers() => _commentPlan.Success.ShouldBeTrue();
    [Fact]
    void should_emit_no_artifacts_when_a_body_names_an_affected_type() =>
        _identifierPlans.Where(item => !item.Plan.Artifacts.IsEmpty).Select(item => item.Type).ShouldBeEmpty();
    [Fact]
    void should_locate_each_import_refusal_at_the_body_that_names_the_affected_type() =>
        _identifierPlans.Where(item => !item.Plan.Diagnostics.Any(diagnostic => diagnostic.Code == "STAGE-IMPORT-001" &&
            diagnostic.Artifact == item.Model.ImplementationRequirements.Single().Source.SemanticId)).Select(item => item.Type).ShouldBeEmpty();
}
#endif
