// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticDependencyIndex;

public class when_indexing_v79_query_operations
{
    [Fact]
    void should_find_the_agent_allowlist_among_the_dependents_of_its_queries()
    {
        var model = SemanticModelSerializer.Deserialize(EsmGoldenVectors.Get(79).Bytes.AsSpan());
        var application = model.Application;
        var options = new CratisRenderingOptions(application.Name, application.Name);
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(model).Plan, CratisRendering.CreateProfile(application.Name, options), new(ArtifactRenderScopeKind.Application, application.Id));
        var index = new SemanticDependencyIndex(new(request, options));

        Assert.All(application.Agents!.Operations, operation => Assert.Contains(application.Id, index.Dependents(operation.Operation)));
    }
}
