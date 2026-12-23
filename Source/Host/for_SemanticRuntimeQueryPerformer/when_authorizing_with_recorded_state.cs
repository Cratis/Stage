// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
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

namespace Cratis.Stage.Host.for_SemanticRuntimeQueryPerformer;

/// <summary>
/// A query can be authorized by a policy that reads recorded state. It is decided against the current world, and state that is missing denies.
/// </summary>
public class when_authorizing_with_recorded_state : Specification
{
    a_semantic_fact_log _log = null!;
    HttpContextAccessor _http = null!;
    IQueryPerformer _performer = null!;
    bool _beforeRecording;
    bool _owner;
    bool _other;
    bool _unauthenticated;
    bool _missing;
    DynamicReadModel? _answer;

    async Task Establish()
    {
        var plan = compiled_plan.From("""
            policy OwnRequest
              reads LeaveRequest as request by requestId
              require request.requestedBy == $identity.id
            module Leave
              feature Requests
                slice StateChange Submit
                  command SubmitRequest
                    requestId String identifier
                    requestedBy String
                    produces RequestSubmitted
                      for requestId
                      requestedBy = requestedBy
                  event RequestSubmitted
                    requestedBy String
                slice StateView Request
                  readmodel LeaveRequest
                    requestId String key
                    requestedBy String
                  query RequestById => LeaveRequest optional
                    by requestId String
                    authorize OwnRequest
                  projection LeaveRequests => LeaveRequest
                    from RequestSubmitted
                      requestId = $eventSourceId
                      requestedBy = requestedBy
            """);
        _log = new();
        _http = new();
        var provider = new SemanticRuntimeQueryPerformerProvider([_log.Runtime(plan, SemanticWorld.Empty)], [new DynamicTypeFactory()], [_http]);
        _performer = provider.Performers.Single(performer => performer.Name == "RequestById");
        _beforeRecording = Authorize("first", "alice");

        // Recorded through another runtime over the same log, so only a read of the current log can see it.
        var submitted = await _log.Runtime(plan, SemanticWorld.Empty).Execute(
            plan.Commands.Values.Single(),
            new Dictionary<string, JsonElement> { ["requestId"] = JsonSerializer.SerializeToElement("first"), ["requestedBy"] = JsonSerializer.SerializeToElement("alice") },
            new ClaimsPrincipal(),
            new(DateTimeOffset.UtcNow, "subject", "name", "user"),
            false);
        Assert.IsType<SemanticAccepted>(submitted);
    }

    async Task Because()
    {
        _other = Authorize("first", "bob");
        _unauthenticated = Authorize("first", null);
        _missing = Authorize("second", "alice");
        _owner = Authorize("first", "alice");
        _answer = await _performer.Perform(Context("first")) as DynamicReadModel;
    }

    [Fact] void should_deny_before_the_state_is_recorded() => _beforeRecording.ShouldBeFalse();
    [Fact] void should_allow_the_owner() => _owner.ShouldBeTrue();
    [Fact] void should_answer_the_owner() => _answer!.Values["requestedBy"].GetString().ShouldEqual("alice");
    [Fact] void should_deny_another_caller() => _other.ShouldBeFalse();
    [Fact] void should_deny_an_unauthenticated_caller() => _unauthenticated.ShouldBeFalse();
    [Fact] void should_deny_when_the_state_is_missing() => _missing.ShouldBeFalse();

    bool Authorize(string request, string? caller)
    {
        // The accessor is async-local, so a context set in Establish does not reach Because.
        _http.HttpContext = new DefaultHttpContext
        {
            User = caller is null ? new() : new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, caller)], "fixture"))
        };
        return _performer.IsAuthorized(Context(request));
    }

    QueryContext Context(string request) =>
        new(_performer.FullyQualifiedName, CorrelationId.NotSet, Paging.NotPaged, Sorting.None, new QueryArguments { ["requestId"] = request });
}
