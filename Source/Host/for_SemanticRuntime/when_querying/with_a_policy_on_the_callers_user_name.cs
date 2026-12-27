// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_querying;

/// <summary>
/// A policy can compare recorded state with the caller's identifier. The owner gets through, and everyone who is not provably the owner does not.
/// </summary>
public class with_a_policy_on_the_callers_user_name : Specification
{
    const string Subject = "preferred_username";

    static readonly Dictionary<string, ClaimsPrincipal> _callers = new()
    {
        ["owner"] = Authenticated(new Claim(ClaimTypes.Name, "alice"), new Claim(ClaimTypes.NameIdentifier, "alice")),
        ["other"] = Authenticated(new Claim(ClaimTypes.Name, "bob"), new Claim(ClaimTypes.NameIdentifier, "bob")),
        ["ambiguous"] = Authenticated(new Claim(ClaimTypes.Name, "alice"), new Claim(ClaimTypes.Name, "bob"), new Claim(ClaimTypes.NameIdentifier, "alice")),
        ["identifier only"] = Authenticated(new Claim(ClaimTypes.NameIdentifier, "alice")),
        ["disagreeing identities"] = new([new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")], "fixture"), new ClaimsIdentity([new Claim(ClaimTypes.Name, "bob")], "fixture")]),
        ["agreeing identities"] = new([new ClaimsIdentity([new Claim(ClaimTypes.Name, "bob")], "fixture"), new ClaimsIdentity([new Claim(ClaimTypes.Name, "bob")], "fixture")]),
        ["another deciding claim"] = Authenticated(new Claim(Subject, "bob"), new Claim(ClaimTypes.NameIdentifier, "alice")),
        ["borrowing"] = new([new ClaimsIdentity([new Claim("name", "carol")], "fixture"), new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")])]),
        ["blank"] = Authenticated(new Claim(Subject, " "), new Claim(ClaimTypes.NameIdentifier, "alice")),
        ["empty"] = Authenticated(new Claim(Subject, string.Empty), new Claim(ClaimTypes.NameIdentifier, "alice")),
        ["unidentified"] = Authenticated(new Claim("name", "alice")),
        ["unauthenticated"] = new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice"), new Claim(ClaimTypes.NameIdentifier, "alice")]))
    };

    readonly Dictionary<string, string[]> _rows = [];
    readonly Dictionary<string, SemanticExecutionResult> _withdrawals = [];
    ISemanticRuntime _runtime = null!;
    SemanticExecutionPlan _plan = null!;

    async Task Establish()
    {
        _plan = compiled_plan.From("""
            policy OwnRequest
              reads LeaveRequest as request by requestId
              require request.requestedBy == $identity.userName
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
                slice StateChange Withdraw
                  command WithdrawRequest
                    requestId String identifier
                    reason String
                    authorize OwnRequest
                    produces RequestWithdrawn
                      for requestId
                      reason = reason
                  event RequestWithdrawn
                    reason String
                slice StateView MyRequests
                  readmodel LeaveRequest
                    requestId String key
                    requestedBy String
                  query MyRequests => LeaveRequest[]
                    narrow OwnRequest
                  projection LeaveRequests => LeaveRequest
                    from RequestSubmitted
                      requestId = $eventSourceId
                      requestedBy = requestedBy
            """);
        _runtime = new a_semantic_fact_log().Runtime(_plan, SemanticWorld.Empty);
        foreach (var (request, requestedBy) in new[] { ("first", "alice"), ("second", "bob"), ("third", " ") })
        {
            var submitted = await Execute("SubmitRequest", new ClaimsPrincipal(), ("requestId", request), ("requestedBy", requestedBy));
            Assert.IsType<SemanticAccepted>(submitted);
        }
    }

    async Task Because()
    {
        var query = _plan.Queries.Values.Single();
        foreach (var (name, caller) in _callers)
        {
            var result = Assert.IsType<SemanticAccepted>(await _runtime.Query(query, SemanticValue.Null, caller));
            _rows[name] = [.. result.Queries.Single().Results.Select(row => ((SemanticTextValue)row.Key).Value)];
            _withdrawals[name] = await Execute("WithdrawRequest", caller, ("requestId", name == "blank" ? "third" : "first"), ("reason", "Changed plans"));
        }
    }

    [Fact] void should_admit_the_model() => new SemanticRuntimeAdmission(_plan).Blocking.ShouldBeEmpty();
    [Fact] void should_return_only_the_owners_records_to_the_owner() => _rows["owner"].ShouldContainOnly("first");
    [Fact] void should_return_only_their_own_records_to_another_caller() => _rows["other"].ShouldContainOnly("second");
    [Fact]
    void should_return_no_rows_to_a_caller_without_a_usable_user_name()
    {
        foreach (var caller in new[] { "ambiguous", "disagreeing identities", "borrowing", "blank", "empty", "identifier only", "unidentified", "unauthenticated" })
            _rows[caller].ShouldBeEmpty();
    }
    [Fact] void should_let_the_owner_run_the_command() => (_withdrawals["owner"] is SemanticAccepted).ShouldBeTrue();
    [Fact]
    void should_not_let_an_identifier_only_caller_run_the_command() =>
        (_withdrawals["identifier only"] is SemanticRejected { Category: SemanticRejectionCategory.Unauthorized }).ShouldBeTrue();

    static ClaimsPrincipal Authenticated(params Claim[] claims) => new(new ClaimsIdentity(claims, "fixture"));

    Task<SemanticExecutionResult> Execute(string command, ClaimsPrincipal caller, params (string Name, string Value)[] values) =>
        _runtime.Execute(
            _plan.Commands.Values.Single(candidate => candidate.Name == command),
            values.ToDictionary(value => value.Name, value => JsonSerializer.SerializeToElement(value.Value)),
            caller,
            new(DateTimeOffset.UtcNow, "subject", "name", "user"),
            false);
}
