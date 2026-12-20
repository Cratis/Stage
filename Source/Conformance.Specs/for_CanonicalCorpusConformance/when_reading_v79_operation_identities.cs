// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Stage.Conformance.Specs.for_CanonicalCorpusConformance.given;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_CanonicalCorpusConformance;

public class when_reading_v79_operation_identities
{
    static readonly ExecutableSemanticModel _model = SemanticModelSerializer.Deserialize(EsmGoldenVectors.Get(79).Bytes.AsSpan());

    [Fact]
    void should_preserve_the_queries_referenced_by_the_agent_allowlist()
    {
        var application = _model.Application;
        var slice = Assert.Single(Assert.Single(Assert.Single(application.Modules).Features).Slices);
        var readModel = Assert.Single(slice.ReadModels);
        var performed = Assert.Single(slice.PerformedQueries);
        var graph = Assert.Single(application.GraphQueries);

        Assert.Equal("ByPerformer", performed.Name);
        Assert.Equal(readModel.Id, performed.ReadModel);
        Assert.Equal("ByGraph", graph.Name);
        Assert.Equal(slice.Id, graph.DeclaringSlice);
        Assert.Equal(readModel.Id, graph.ReadModel);
        Assert.NotEqual(performed.Id, graph.Id);

        var operations = application.Agents!.Operations;
        Assert.All(operations, operation => Assert.Equal(SemanticAgentOperationKind.Query, operation.Kind));
        Assert.Equal<SemanticId?>([performed.Id, graph.Id], operations.Select(operation => (SemanticId?)operation.Operation));
    }

    [Fact]
    async Task should_admit_v79_in_the_host_without_enabling_graph_query_rendering()
    {
        var vector = new conformance_vector("EsmGoldenVectors.V79", nameof(EsmGoldenVectors), _model, null);
        var host = await conformance_outcomes.Execute(conformance_surface.Host, vector);
        var renderer = await conformance_outcomes.Execute(conformance_surface.Renderer, vector);

        Assert.Equal("supported", host.Outcome);
        Assert.Equal("STAGE-ESM-068", Assert.Single(renderer.Refusals).Code);
    }
}
#endif
