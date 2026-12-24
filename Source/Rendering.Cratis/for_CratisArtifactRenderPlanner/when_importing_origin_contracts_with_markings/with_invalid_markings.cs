// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_markings;

public class with_invalid_markings : given.marked_origin_contracts
{
    const string UnknownMarking = "not-a-standard-marking";
    (string Case, string Manifest)[] _inputs = null!;
    (string Case, CratisPlanResult Result)[] _results = null!;

    void Establish()
    {
        var v1 = Manifest("Uuid");
        var (v2, _) = DeliveryManifest();
        var (v3, _) = DeliveryManifest(includeMarkings: true);
        _inputs =
        [
            ("version 1 with markings", MarkEventProperty(v1, "orderId", []).Write()),
            ("version 2 with markings", MarkEventProperty(v2, "orderId", []).Write()),
            ("version 3 without markings", (v2 with { Version = 3 }).Write()),
            ("unmarked event property", MarkEventProperty(v3, "orderId", default).Write()),
            ("unmarked composite member", MarkCompositeMember(v3, "label", default).Write()),
            ("unknown marking", MarkEventProperty(v3, "orderId", [UnknownMarking]).Write()),
            ("repeated marking", MarkEventProperty(v3, "orderId", ["personal", "personal"]).Write()),
            ("null markings", v3.Write().Replace("\"compliance\": []", "\"compliance\": null", StringComparison.Ordinal)),
            ("null marking", MarkEventProperty(v3, "orderId", [null!]).Write())
        ];
    }

    void Because() => _results = [.. _inputs.Select(input => (input.Case, PlanImport(ProjectPath, input.Manifest)))];

    [Fact] void should_refuse_each_invalid_manifest() => _results.Where(item => item.Result.Success).Select(item => item.Case).ShouldBeEmpty();
    [Fact] void should_emit_no_artifacts() => _results.Where(item => !item.Result.Artifacts.IsEmpty).Select(item => item.Case).ShouldBeEmpty();
    [Fact]
    void should_report_only_the_invalid_import_options_diagnostic() =>
        _results.Where(item => item.Result.Diagnostics is not [{ Code: "STAGE-PLAN-035" }]).Select(item => item.Case).ShouldBeEmpty();
    [Fact]
    void should_not_repeat_the_unknown_marking() =>
        _results.SelectMany(item => item.Result.Diagnostics).ShouldNotContain(diagnostic => diagnostic.Message.Contains(UnknownMarking, StringComparison.Ordinal));
}
#endif
