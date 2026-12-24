// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_shared_types;

public class with_invalid_shared_type_manifests : given.origin_contract_imports
{
    (string Case, string Manifest)[] _inputs = null!;
    (string Case, CratisPlanResult Result)[] _results = null!;

    void Establish()
    {
        var v1 = Manifest("Uuid");
        var (v2, _) = DeliveryManifest();
        var enumeration = v2.Definitions.Single(definition => definition.Kind == "enum");
        var properties = v2.Events.Single().Properties;
        var labels = properties.Single(property => property.Name == "labels");
        _inputs =
        [
            ("missing definitions", (v1 with { Version = 2 }).Write()),
            ("missing definition", (v2 with { Definitions = v2.Definitions.Remove(enumeration) }).Write()),
            ("unknown element", WithEventProperties(v2, properties.Replace(labels, labels with { Element = "unknown" })).Write()),
            ("wrong definition shape", (v2 with { Definitions = v2.Definitions.Replace(enumeration, enumeration with { Shape = new string('0', 64) }) }).Write()),
            ("version 1 with definitions", (v1 with { Definitions = [] }).Write())
        ];
    }

    void Because() => _results = [.. _inputs.Select(input => (input.Case, PlanImport(ProjectPath, input.Manifest)))];

    [Fact] void should_refuse_each_invalid_manifest() => _results.Where(item => item.Result.Success).Select(item => item.Case).ShouldBeEmpty();
    [Fact] void should_emit_no_artifacts() => _results.Where(item => !item.Result.Artifacts.IsEmpty).Select(item => item.Case).ShouldBeEmpty();
    [Fact]
    void should_report_only_the_invalid_import_options_diagnostic() =>
        _results.Where(item => item.Result.Diagnostics is not [{ Code: "STAGE-PLAN-035" }]).Select(item => item.Case).ShouldBeEmpty();
}
#endif
