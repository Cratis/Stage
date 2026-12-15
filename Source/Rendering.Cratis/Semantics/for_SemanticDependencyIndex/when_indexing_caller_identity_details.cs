// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticDependencyIndex;

public class when_indexing_caller_identity_details
{
    [Fact]
    void should_retain_the_application_as_a_dependent_of_a_query_used_by_identity_details()
    {
        var model = SemanticModelSerializer.Deserialize(EsmGoldenVectors.Get(81).Bytes.AsSpan());
        var application = model.Application;
        var source = application.Identity!.Details.Select(detail => detail.Source).OfType<SemanticQueryIdentitySource>().Single();
        var options = new CratisRenderingOptions(application.Name, application.Name);
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(model).Plan, CratisRendering.CreateProfile(application.Name, options), new(ArtifactRenderScopeKind.Application, application.Id));

        var index = new SemanticDependencyIndex(new(request, options));

        Assert.True(index.IsSemanticGraphComplete, string.Join(Environment.NewLine, index.IncompleteReasons));
        Assert.Contains(application.Id, index.Dependents(source.Query));
    }
}
