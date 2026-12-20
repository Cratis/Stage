// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Queries;
using Cratis.Execution;
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntimeQueryPerformer;

public class when_performing_membership_queries : Specification
{
    IQueryPerformer _performer = null!;

    void Establish()
    {
        var model = SemanticModelSerializer.Deserialize(QueryMembershipFilterCorpus.V67.EsmBytes.AsSpan());
        var plan = SemanticExecutionPlan.Compile(model).Plan;
        var fixtures = plan.Specifications.Values.Single(specification => specification.Name == "NoArgument").GivenReadModels;
        var world = SemanticWorld.Create([], [.. fixtures.Select(fixture => new SemanticReadModelInstance(fixture.ReadModel, fixture.Key, fixture.Values))]);
        var runtime = new a_semantic_fact_log().Runtime(plan, world);
        var provider = new SemanticRuntimeQueryPerformerProvider([runtime], [new DynamicTypeFactory()], [new HttpContextAccessor { HttpContext = new DefaultHttpContext() }]);
        _performer = provider.Performers.Single(performer => performer.Name == "ListTasks");
    }

    [Theory]
    [InlineData("label", "urgent", "a")]
    [InlineData("tag", "follow-up", "a")]
    [InlineData("label", "URGENT", "")]
    [InlineData("tag", "follow", "")]
    [InlineData("label", "", "a,b")]
    [InlineData("tag", null, "a,b")]
    public async Task should_apply_exact_membership_only_for_nonempty_arguments(string filter, string? argument, string expectedIds)
    {
        var result = await _performer.Perform(new QueryContext(
            _performer.FullyQualifiedName, CorrelationId.NotSet, Paging.NotPaged, Sorting.None, new QueryArguments { [filter] = argument }));

        ((object[])result!).Cast<DynamicReadModel>().Select(row => row.Id).ShouldContainOnly(expectedIds.Split(',', StringSplitOptions.RemoveEmptyEntries));
    }
}
