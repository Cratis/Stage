// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Arc.Neo4j;
using Cratis.Arc.Queries;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticGraphQueryPerformer.given;

/// <summary>
/// Groups whose members a graph query gives out to the owner that is recorded for the group.
/// </summary>
public class owned_groups : Specification
{
    const string Source = """
        policy IsOwner
          reads GroupOwner as group by groupId
          require group.owner == $identity.id
        policy IsReader
          require claim "access" matches "reader"
        module Organization
          feature Chart
            slice StateChange Create
              command CreateGroup
                groupId String identifier
                name String
                owner String
                produces GroupCreated
                  for groupId
                  name = name
                  owner = owner
              event GroupCreated
                name String
                owner String
            slice StateView Owners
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
              query GroupById => DELIVERYGroupRow[] graph Organization
                by groupId String
                authorize AUTHORIZATION
                match group:Group
                where group.groupId = $groupId
                return
                  groupId = group.groupId
                  name = group.name
        """;

    internal a_semantic_fact_log _log = null!;
    protected SemanticExecutionPlan _plan = null!;

    void Establish() => _log = new();

    internal SemanticRuntime Runtime(string authorization = "IsOwner", string delivery = "")
    {
        _plan = compiled_plan.From(Source.Replace("AUTHORIZATION", authorization, StringComparison.Ordinal).Replace("DELIVERY", delivery, StringComparison.Ordinal));
        return _log.Runtime(_plan, SemanticWorld.Empty);
    }

    protected static IQueryPerformer Performer(ISemanticRuntime runtime, HttpContext http, IGraphSessionFactory? sessions = null)
    {
        var services = new ServiceCollection();
        if (sessions is not null) services.AddSingleton(sessions);
        var provider = new SemanticRuntimeQueryPerformerProvider([runtime], [new DynamicTypeFactory()], [new HttpContextAccessor { HttpContext = http }], services.BuildServiceProvider());
        return provider.Performers.Single(performer => performer.Name == "GroupById");
    }

    protected static HttpContext Request(string? caller, params Claim[] claims) => new DefaultHttpContext
    {
        User = caller is null ? new() : new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, caller), .. claims], "fixture"))
    };

    protected static QueryContext Context(IQueryPerformer performer, string? group = "engineering") =>
        new(performer.FullyQualifiedName, CorrelationId.NotSet, Paging.NotPaged, Sorting.None, group is null ? [] : new QueryArguments { ["groupId"] = group });

    protected static IEnumerable<string?> Names(object? answer) => ((IEnumerable<object>)answer!).Cast<DynamicReadModel>().Select(row => row.Values["name"].GetString());

    // Recorded through another runtime over the same log, so only a read of the current log can see it.
    protected async Task Record(string group, string owner)
    {
        var recorded = await _log.Runtime(_plan, SemanticWorld.Empty).Execute(
            _plan.Commands.Values.Single(),
            new Dictionary<string, JsonElement>
            {
                ["groupId"] = JsonSerializer.SerializeToElement(group),
                ["name"] = JsonSerializer.SerializeToElement(group),
                ["owner"] = JsonSerializer.SerializeToElement(owner)
            },
            new ClaimsPrincipal(),
            new(DateTimeOffset.UtcNow, "subject", "name", "user"),
            false);
        Assert.IsType<SemanticAccepted>(recorded);
    }
}
