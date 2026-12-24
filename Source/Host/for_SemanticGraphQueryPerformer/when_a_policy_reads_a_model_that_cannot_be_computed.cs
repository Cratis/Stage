// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticGraphQueryPerformer.given;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticGraphQueryPerformer;

/// <summary>
/// A read model that no implementation computes looks empty. Deciding from it would deny the owner, so the query is refused as unsupported.
/// </summary>
public class when_a_policy_reads_a_model_that_cannot_be_computed : owned_groups
{
    HttpContext _http = null!;
    SemanticExecutionPlan _opaque = null!;
    bool _authorized;
    Exception? _refusal;

    void Establish()
    {
        _http = Request("alice");
        _opaque = compiled_plan.From("""
            policy IsOwner
              reads GroupOwner as group by groupId
              require group.owner == $identity.id
            module Organization
              feature Chart
                slice StateView Groups
                  event GroupCreated
                    name String
                    owner String
                  readmodel GroupOwner
                    groupId String key
                    owner String
                  reducer GroupOwnerReducer => GroupOwner
                    on GroupCreated
                      ```csharp
                      return new GroupOwner(GroupId: context.Key, Owner: context.Event.Owner);
                      ```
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
                    authorize IsOwner
                    match group:Group
                    where group.groupId = $groupId
                    return
                      groupId = group.groupId
                      name = group.name
            """);
    }

    async Task Because()
    {
        var performer = Performer(_log.Runtime(_opaque, SemanticWorld.Empty), _http);
        _authorized = performer.IsAuthorized(Context(performer));
        _refusal = await Catch.Exception(async () => await performer.Perform(Context(performer)));
    }

    [Fact] void should_not_deny_the_caller() => _authorized.ShouldBeTrue();
    [Fact] void should_refuse_the_query_as_unsupported() => _refusal.ShouldBeOfExactType<SemanticQueryUnsupported>();
    [Fact] void should_name_the_missing_capability() => _http.Response.Headers["Stage-Unsupported-Capability"].ToString().ShouldEqual("Authorization");
    [Fact] void should_report_the_query_as_unsupported() => new SemanticRuntimeAdmission(_opaque).Entries.ShouldContain(entry => entry.Kind == "query" && entry.Status == "unsupported" && entry.Capability == "Authorization");
}
