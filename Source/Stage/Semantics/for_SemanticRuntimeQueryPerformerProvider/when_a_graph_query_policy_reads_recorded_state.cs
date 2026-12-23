// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Arc.Queries;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Api;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticRuntimeQueryPerformerProvider;

/// <summary>
/// Recorded state is not available to the policies of a graph query, so a caller only such a policy keeps out is told that instead of being denied.
/// </summary>
public class when_a_graph_query_policy_reads_recorded_state
{
    const string Source = """
        policy IsOwner
          reads GroupOwner as group by groupId
          require group.owner == $identity.id
        policy IsReader
          require claim "access" matches "reader"
        policy IsGroupMember
          require claim "group" matches groupId
        module Organization
          feature Chart
            slice StateView Owners
              event GroupCreated
                name String
                owner String
              readmodel GroupOwner
                groupId String key
                owner String
              projection GroupOwners => GroupOwner
                from GroupCreated
                  groupId = $eventSourceId
                  owner = owner
            slice StateView Groups
              graph Organization
                node Group
                  groupId String key
                  name String
              projection OrganizationGraph => graph Organization
                node Group
                  from GroupCreated key $eventSourceId
                    groupId = $eventSourceId
                    name = name
              readmodel GroupRow
                groupId String key
                name String
              query GroupById => GroupRow[] graph Organization
                by groupId String
                authorize AUTHORIZATION
                match group:Group
                where group.groupId = $groupId
                return
                  groupId = group.groupId
                  name = group.name
        """;

    [Theory]
    [InlineData("IsOwner", false, true)]
    [InlineData("IsReader and IsOwner", true, true)]
    [InlineData("IsReader and IsOwner", false, false)]
    [InlineData("IsReader or IsOwner", false, true)]
    [InlineData("IsGroupMember and IsOwner", false, true)]
    public async Task should_refuse_only_what_recorded_state_would_decide(string authorization, bool reader, bool undecided)
    {
        var (performer, http, _) = Performer(authorization, reader);

        Assert.Equal(undecided, performer.IsAuthorized(Context(performer)));
        if (undecided)
        {
            await Assert.ThrowsAsync<SemanticQueryUnsupported>(async () => await performer.Perform(Context(performer)));
            Assert.Equal("Authorization", http.Response.Headers["Stage-Unsupported-Capability"].ToString());
        }
        else
        {
            await Assert.ThrowsAsync<SemanticQueryRejected>(async () => await performer.Perform(Context(performer)));
        }
    }

    [Fact]
    public async Task should_answer_a_caller_another_policy_allows()
    {
        var (performer, _, _) = Performer("IsReader or IsOwner", true);

        Assert.True(performer.IsAuthorized(Context(performer)));
        Assert.NotNull(await performer.Perform(Context(performer)));
    }

    [Theory]
    [InlineData("engineering", true)]
    [InlineData("sales", false)]
    [InlineData(null, false)]
    public async Task should_compare_a_claim_with_the_argument_of_the_query(string? group, bool allowed)
    {
        var (performer, _, _) = Performer("IsGroupMember", false);
        var context = Context(performer, group);

        Assert.Equal(allowed, performer.IsAuthorized(context));
        if (allowed)
        {
            Assert.NotNull(await performer.Perform(context));
        }
        else
        {
            await Assert.ThrowsAsync<SemanticQueryRejected>(async () => await performer.Perform(context));
        }
    }

    [Fact]
    public void should_deny_a_member_of_another_group_whatever_the_state_says()
    {
        var (performer, _, _) = Performer("IsGroupMember and IsOwner", false);

        Assert.False(performer.IsAuthorized(Context(performer, "sales")));
    }

    [Fact]
    public void should_report_the_query_without_blocking_the_model()
    {
        var (_, _, plan) = Performer("IsOwner", false);
        var admission = new SemanticRuntimeAdmission(plan);

        Assert.Contains(admission.Entries, entry => (entry.Kind, entry.Status, entry.Capability) == ("query", "unsupported", "Authorization"));
        Assert.Empty(admission.Blocking);
    }

    static QueryContext Context(IQueryPerformer performer, string? group = "engineering") =>
        new(performer.FullyQualifiedName, CorrelationId.NotSet, Paging.NotPaged, Sorting.None, group is null ? [] : new QueryArguments { ["groupId"] = group });

    static (IQueryPerformer Performer, HttpContext Http, SemanticExecutionPlan Plan) Performer(string authorization, bool reader)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Organization"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("organization"), "organization", "Organization.play", Source.Replace("AUTHORIZATION", authorization, StringComparison.Ordinal));
        var compilation = new SemanticModelCompiler().Compile("Organization", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join("; ", compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model).Plan;
        var http = new DefaultHttpContext();
        Claim[] claims = [new Claim("sub", "alice"), new Claim("group", "engineering"), .. reader ? [new Claim("access", "reader")] : Array.Empty<Claim>()];
        http.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "fixture"));
        var runtime = new SemanticRuntime(plan, Substitute.For<IAppendSemanticFacts>(), SemanticWorld.Empty);
        var provider = new SemanticRuntimeQueryPerformerProvider([runtime], [new DynamicTypeFactory()], [new HttpContextAccessor { HttpContext = http }]);

        return (provider.Performers.Single(performer => performer.Name == "GroupById"), http, plan);
    }
}
