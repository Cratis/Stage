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

public class when_exporting_event_contracts_with_markings : Specification
{
    static readonly string[] _marked = ["personal", "special:health", "criminal"];
    ExecutableSemanticModel _model = null!;
    SemanticExecutionPlan _executionPlan = null!;
    string _text = null!;
    OriginContractsManifest? _manifest;

    OriginContractsManifest Manifest => _manifest ?? throw new InvalidOperationException("No readable origin contract manifest was exported.");

    void Establish()
    {
        var origin = when_capturing_an_event_from_imported_origin_contracts.OriginModel();
        _model = ExecutableSemanticModel.Create(LanguageVersion.V13, SemanticVersion.V13, origin.Application with
        {
            Concepts = [.. origin.Application.Concepts.Select(concept => concept.Name == "ShipmentOrderId"
                ? concept with { Compliance = new(new("health", true), null) }
                : concept)]
        });
        var execution = SemanticExecutionPlan.Compile(_model);
        if (execution is not { Success: true, Plan: { } plan }) throw new InvalidOperationException(string.Join(Environment.NewLine, execution.Issues));
        _executionPlan = plan;
    }

    void Because()
    {
        var plan = CratisRendering.Plan(_model, _executionPlan, new(ArtifactRenderScopeKind.Application, _model.Application.Id), new("Shipping", "Shipping"));
        var artifact = plan.Artifacts.Single(artifact => artifact.RelativePath.EndsWith(".Events.Contracts.json", StringComparison.Ordinal));
        _text = Encoding.UTF8.GetString(artifact.Bytes.AsSpan());
        OriginContractsManifest.TryRead(_text, out _manifest);
    }

    [Fact] void should_export_version_three() => Manifest.Version.ShouldEqual(3);
    [Fact] void should_keep_the_wire_bytes_when_written_again() => Manifest.Write().ShouldEqual(_text);
    [Fact] void should_state_the_marking_of_an_event_property() => EventProperty("orderId").Compliance.ShouldEqualInOrder(_marked);
    [Fact] void should_state_the_marking_of_collection_elements() => EventProperty("labels").Compliance.ShouldEqualInOrder(_marked);
    [Fact]
    void should_state_the_marking_of_a_composite_member() =>
        Manifest.Definitions.Single(definition => definition.Kind == "composite").Properties.Single(property => property.Name == "label").Compliance.ShouldEqualInOrder(_marked);
    [Fact] void should_state_that_other_values_are_not_marked() => EventProperty("carriers").Compliance.ShouldBeEmpty();

    OriginContractProperty EventProperty(string name) => Manifest.Events.Single().Properties.Single(property => property.Name == name);
}
#endif
