// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_markings;

public class that_the_consumer_does_not_state : given.marked_origin_contracts
{
    (string Case, string Path, SemanticId Event, CratisPlanResult Result)[] _results = null!;

    void Because()
    {
        var (origin, consumer) = DeliveryManifest(includeMarkings: true);
        var primitive = Manifest("Uuid") with { Version = 3, Definitions = [] };
        _results =
        [
            .. Plan("no marking", origin, consumer, null, ["personal"]),
            .. Plan("no special category", origin, consumer, new(new(), null), ["personal", "special:health"]),
            .. Plan("another secret scope", origin, consumer, new(null, new("subject")), ["secret:namespace"]),
            ("a primitive", "orderId", ForeignEvent().Id, PlanImport(ProjectPath, MarkEventProperty(primitive, "orderId", ["personal"]).Write()))
        ];
    }

    [Fact] void should_refuse_each_import() => _results.Where(item => item.Result.Success).Select(item => item.Case).ShouldBeEmpty();
    [Fact] void should_emit_no_artifacts() => _results.Where(item => !item.Result.Artifacts.IsEmpty).Select(item => item.Case).ShouldBeEmpty();
    [Fact]
    void should_report_the_path_of_each_value_on_the_foreign_event() =>
        _results.Where(item => !item.Result.Diagnostics.Any(diagnostic => diagnostic.Code == "STAGE-IMPORT-001" && diagnostic.Artifact == item.Event &&
            diagnostic.Message.Contains($"'{item.Path}'", StringComparison.Ordinal))).Select(item => $"{item.Case}: {item.Path}").ShouldBeEmpty();

    IEnumerable<(string, string, SemanticId, CratisPlanResult)> Plan(
        string name,
        OriginContractsManifest origin,
        ExecutableSemanticModel consumer,
        SemanticConceptCompliance? here,
        ImmutableArray<string> atOrigin)
    {
        var marked = here is null ? consumer : MarkConcept(consumer, here);
        var result = PlanImport(ProjectPath, MarkCompositeMember(MarkEventProperty(origin, "labels", atOrigin), "label", atOrigin).Write(), marked);
        return [(name, "labels[]", ForeignEvent(marked).Id, result), (name, "delivery.label", ForeignEvent(marked).Id, result)];
    }
}
#endif
