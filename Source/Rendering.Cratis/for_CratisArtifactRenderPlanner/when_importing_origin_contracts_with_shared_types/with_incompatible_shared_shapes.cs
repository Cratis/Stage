// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_shared_types;

public class with_incompatible_shared_shapes : given.origin_contract_imports
{
    ExecutableSemanticModel _consumer = null!;
    SemanticId _foreign;
    (string Case, string Path, string Manifest)[] _inputs = null!;
    (string Case, string Path, CratisPlanResult Result)[] _results = null!;

    void Establish()
    {
        var (origin, consumer) = DeliveryManifest();
        _consumer = consumer;
        _foreign = ForeignEvent(consumer).Id;
        var enumeration = origin.Definitions.Single(definition => definition.Kind == "enum");
        var members = enumeration.Members;
        var composite = origin.Definitions.Single(definition => definition.Kind == "composite");
        var properties = composite.Properties;
        var label = properties.Single(property => property.Name == "label");
        var payload = origin.Events.Single().Properties;
        var labels = payload.Single(property => property.Name == "labels");
        _inputs =
        [
            ("enum number", "carrier", WithMembers(members.SetItem(0, members[0] with { Value = 2 })).Write()),
            ("renamed enum member", "carrier", WithMembers(members.SetItem(0, members[0] with { Name = "Air" })).Write()),
            ("extra enum member", "carrier", WithMembers(members.Add(new("Air", 2))).Write()),
            ("missing property", "delivery.label", WithCompositeProperties(properties.Remove(label)).Write()),
            ("nested primitive", "delivery.label", WithCompositeProperties(properties.Replace(label, label with { Primitive = "Text" })).Write()),
            ("element type", "labels[]", WithEventProperties(origin, payload.Replace(labels, labels with { Primitive = "Text" })).Write()),
            ("single value", "labels", WithEventProperties(origin, payload.Replace(labels, new(labels.Name, "concept", labels.Primitive, labels.Type, labels.Optional))).Write()),
            ("optional member", "delivery.label", WithCompositeProperties(properties.Replace(label, label with { Optional = true })).Write())
        ];

        OriginContractsManifest WithMembers(ImmutableArray<OriginContractEnumMember> changed) => origin with
        {
            Definitions = origin.Definitions.Replace(enumeration, OriginContractDefinition.Create(enumeration.Type, enumeration.Kind, changed, []))
        };

        OriginContractsManifest WithCompositeProperties(ImmutableArray<OriginContractProperty> changed) => origin with
        {
            Definitions = origin.Definitions.Replace(composite, OriginContractDefinition.Create(composite.Type, composite.Kind, [], changed))
        };
    }

    void Because() => _results = [.. _inputs.Select(item => (item.Case, item.Path, PlanImport(ProjectPath, item.Manifest, _consumer)))];

    [Fact] void should_refuse_each_incompatible_shape() => _results.Where(item => item.Result.Success).Select(item => item.Case).ShouldBeEmpty();
    [Fact] void should_emit_no_artifacts() => _results.Where(item => !item.Result.Artifacts.IsEmpty).Select(item => item.Case).ShouldBeEmpty();
    [Fact]
    void should_locate_each_import_refusal_at_the_event_and_property_path() =>
        _results.Where(item => !item.Result.Diagnostics.Any(diagnostic => diagnostic.Code == "STAGE-IMPORT-001" && diagnostic.Artifact == _foreign &&
            diagnostic.Message.Contains(item.Path, StringComparison.Ordinal))).Select(item => item.Case).ShouldBeEmpty();
}
#endif
