// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_shared_types;

public class with_protected_concepts : given.origin_contract_imports
{
    (string Path, string Concept, OriginContractsManifest Manifest, LoadedSemanticModel Marked, LoadedSemanticModel Unmarked)[] _cases = null!;
    (string Path, string Concept, SemanticId Event, ArtifactRenderPlan Marked, ArtifactRenderPlan Unmarked)[] _results = null!;

    void Establish() => _cases =
    [
        Importing("delivery.label", "delivery"),
        Importing("envelope.delivery.label", "envelope"),
        Importing("delivery.label[]", "delivery"),
        Importing("delivery.carrier", "delivery", isEnum: true),
        Importing("carrier", "carrier", isEnum: true),
        Importing("carriers[]", "carriers", isEnum: true),
        Importing("delivery.label", "delivery", includeMarkings: true),
        Importing("delivery.carrier", "delivery", isEnum: true, includeMarkings: true),
        Importing("carrier", "carrier", isEnum: true, includeMarkings: true),
        Importing("carriers[]", "carriers", isEnum: true, includeMarkings: true)
    ];

    void Because() => _results = [.. _cases.Select(item => (item.Path, item.Concept, ForeignEvent(item.Marked.Model).Id,
        PlanSelected(item.Manifest, item.Marked), PlanSelected(item.Manifest, item.Unmarked)))];

    [Fact]
    void should_report_each_refusal_on_the_foreign_event_at_the_protected_property_path() =>
        _results.Where(item => !item.Marked.Diagnostics.Any(diagnostic => diagnostic.Code == "STAGE-IMPORT-001" && diagnostic.Artifact == item.Event &&
            diagnostic.Message.Contains($"'{item.Path}'", StringComparison.Ordinal) && diagnostic.Message.Contains($"'{item.Concept}'", StringComparison.Ordinal)))
            .Select(item => item.Path).ShouldBeEmpty();
    [Fact] void should_emit_no_artifacts_for_any_protected_shape() => _results.Where(item => !item.Marked.Artifacts.IsEmpty).Select(item => item.Path).ShouldBeEmpty();
    [Fact] void should_accept_each_unmarked_shape() => _results.Where(item => !item.Unmarked.Success).Select(item => item.Path).ShouldBeEmpty();

    (string, string, OriginContractsManifest, LoadedSemanticModel, LoadedSemanticModel) Importing(string path, string propertyName, bool isEnum = false, bool includeMarkings = false)
    {
        var (manifest, model) = DeliveryManifest(includeMarkings: includeMarkings);
        var foreign = ForeignEvent(model);
        var delivery = model.Application.Types.Single();
        var members = model.Application.Types;
        var eventProperties = manifest.Events.Single().Properties;
        var property = foreign.Properties.Single(item => item.Name == (propertyName == "envelope" ? "delivery" : propertyName));
        var originProperty = eventProperties.Single(item => item.Name == property.Name);
        if (propertyName == "envelope")
        {
            var envelope = new SemanticCompositeType(
                SemanticId.Create(SemanticKind.CompositeType, "Envelope"),
                "Envelope",
                [property with { Id = SemanticId.Create(SemanticKind.Property, "Envelope.delivery") }]);
            members = members.Add(envelope);
            const string originType = "Shipping.Common.Envelope";
            manifest = manifest with
            {
                Types = manifest.Types.Add(originType),
                Definitions = manifest.Definitions.Add(OriginContractDefinition.Create(originType, "composite", [], [originProperty]))
            };
            property = property with { Name = propertyName, Type = property.Type with { Target = envelope.Id } };
            originProperty = originProperty with { Name = propertyName, Type = originType };
        }
        else if (path == "delivery.label[]")
        {
            var label = delivery.Properties.Single(item => item.Name == "label");
            members = members.Replace(delivery, delivery with { Properties = delivery.Properties.Replace(label, label with { Type = label.Type with { IsCollection = true } }) });
            var definition = manifest.Definitions.Single(item => item.Kind == "composite");
            var originLabel = definition.Properties.Single(item => item.Name == label.Name);
            var originLabels = eventProperties.Single(item => item.Name == "labels") with { Name = label.Name };
            manifest = manifest with { Definitions = manifest.Definitions.Replace(definition, OriginContractDefinition.Create(definition.Type, "composite", [], definition.Properties.Replace(originLabel, originLabels))) };
        }

        manifest = WithEventProperties(manifest, [eventProperties.Single(item => item.Name == "orderId"), originProperty]);
        var application = TransformSlices(model.Application, slice => slice with
        {
            Events = [.. slice.Events.Select(contract => contract.Id == foreign.Id
                ? contract with { Properties = [contract.Properties.Single(item => item.Name == "orderId"), property] }
                : contract)]
        }) with
        { Types = members };
        var unmarked = ExecutableSemanticModel.Create(model.LanguageVersion, model.SemanticVersion, application);
        var concept = isEnum ? "CarrierKind" : "ShipmentOrderId";
        var markedApplication = Protect(application, concept);
        var marked = isEnum
            ? WithUncheckedEnumMarking(markedApplication)
            : ExecutableSemanticModel.Create(LanguageVersion.V13, SemanticVersion.V13, markedApplication);
        return (path, concept, manifest, new(marked, SemanticExecutionPlan.Compile(marked).Plan), new(unmarked, SemanticExecutionPlan.Compile(unmarked).Plan));
    }

    // ESM validation rejects marked enums. Bypass it only in these fixtures to exercise Stage's own import admission.
    static ExecutableSemanticModel WithUncheckedEnumMarking(SemanticApplication application) =>
        (ExecutableSemanticModel)typeof(ExecutableSemanticModel).GetMethod("CreateValidated", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [LanguageVersion.V13, SemanticVersion.V13, application])!;

    static SemanticApplication Protect(SemanticApplication application, string name) => application with
    {
        Concepts = [.. application.Concepts.Select(concept => concept.Name == name ? concept with { Compliance = new(null, new()) } : concept)]
    };
}
#endif
