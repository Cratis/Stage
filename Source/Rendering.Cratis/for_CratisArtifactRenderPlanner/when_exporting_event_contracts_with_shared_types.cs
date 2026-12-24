// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_exporting_event_contracts_with_shared_types : Specification
{
    ExecutableSemanticModel _model = null!;
    SemanticExecutionPlan _executionPlan = null!;
    ArtifactRenderPlan _plan = null!;
    bool _read;
    OriginContractsManifest? _manifest;

    OriginContractsManifest Manifest => _manifest ?? throw new InvalidOperationException("No readable origin contract manifest was exported.");

    OriginContractEvent PublicEvent => Manifest.Events.Single();
    OriginContractProperty Carrier => PublicEvent.Properties.Single(property => property.Name == "carrier");
    OriginContractProperty Carriers => PublicEvent.Properties.Single(property => property.Name == "carriers");
    OriginContractDefinition EnumDefinition => Manifest.Definitions.Single(definition => definition.Type == Carrier.Type);
    OriginContractDefinition CompositeDefinition => Manifest.Definitions.Single(definition => definition.Kind == "composite");

    void Establish()
    {
        _model = when_capturing_an_event_from_imported_origin_contracts.OriginModel();
        var execution = SemanticExecutionPlan.Compile(_model);
        if (execution is not { Success: true, Plan: { } plan }) throw new InvalidOperationException(string.Join(Environment.NewLine, execution.Issues));
        _executionPlan = plan;
    }

    void Because()
    {
        _plan = CratisRendering.Plan(_model, _executionPlan, new(ArtifactRenderScopeKind.Application, _model.Application.Id), new("Shipping", "Shipping"));
        if (_plan.Artifacts.SingleOrDefault(artifact => artifact.RelativePath.EndsWith(".Events.Contracts.json", StringComparison.Ordinal)) is { } artifact)
        {
            _read = OriginContractsManifest.TryRead(Encoding.UTF8.GetString(artifact.Bytes.AsSpan()), out _manifest);
        }
    }

    [Fact] void should_plan_the_origin() => _plan.Success.ShouldBeTrue();
    [Fact] void should_export_a_readable_manifest() => _read.ShouldBeTrue();
    [Fact] void should_export_version_two() => Manifest.Version.ShouldEqual(2);
    [Fact] void should_export_the_one_public_event() => Manifest.Events.Length.ShouldEqual(1);
    [Fact] void should_describe_carriers_as_a_collection() => Carriers.Kind.ShouldEqual("collection");
    [Fact] void should_describe_carrier_elements_as_enums() => Carriers.Element.ShouldEqual("enum");
    [Fact] void should_use_the_same_enum_type_for_scalar_carriers_and_collection_elements() => Carriers.Type.ShouldEqual(Carrier.Type);
    [Fact]
    void should_describe_the_enum_member_names_and_assigned_values() =>
        EnumDefinition.Members.ShouldEqualInOrder(new OriginContractEnumMember("Rail", -1), new OriginContractEnumMember("Road", 90));
    [Fact]
    void should_describe_composite_properties_in_constructor_order() =>
        CompositeDefinition.Properties.Select(property => property.Name).ShouldEqualInOrder("label", "carrier", "note");
    [Fact] void should_reference_the_same_enum_type_from_the_composite() => CompositeDefinition.Properties[1].Type.ShouldEqual(Carrier.Type);
    [Fact]
    void should_not_state_markings() =>
        PublicEvent.Properties.Concat(CompositeDefinition.Properties).ShouldEachConformTo(property => property.Compliance.IsDefault);
}
#endif
