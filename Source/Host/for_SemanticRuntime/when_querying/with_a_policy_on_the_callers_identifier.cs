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
public class with_a_policy_on_the_callers_identifier : Specification
{
    const string Subject = "urn:cratis:identity:subject";

    static readonly Dictionary<string, ClaimsPrincipal> _callers = new()
    {
        ["owner"] = Authenticated(new Claim(ClaimTypes.NameIdentifier, "alice"), new Claim("sub", "alice")),
        ["other"] = Authenticated(new Claim(ClaimTypes.NameIdentifier, "bob"), new Claim("sub", "bob")),
        ["ambiguous"] = Authenticated(new Claim(ClaimTypes.NameIdentifier, "alice"), new Claim(ClaimTypes.NameIdentifier, "bob"), new Claim("sub", "alice")),
        ["differently cased"] = Authenticated(new Claim("sub", "alice"), new Claim("SUB", "bob")),
        ["disagreeing identities"] = new([new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "alice")], "fixture"), new ClaimsIdentity([new Claim("sub", "bob")], "fixture")]),
        ["agreeing identities"] = new([new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "bob")], "fixture"), new ClaimsIdentity([new Claim("sub", "bob")], "fixture")]),
        ["another deciding claim"] = Authenticated(new Claim(Subject, "bob"), new Claim("sub", "alice")),
        ["borrowing"] = new([new ClaimsIdentity([new Claim("name", "carol")], "fixture"), new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "alice")])]),
        ["blank"] = Authenticated(new Claim(Subject, " "), new Claim("sub", "alice")),
        ["empty"] = Authenticated(new Claim(Subject, string.Empty), new Claim("sub", "alice")),
        ["unidentified"] = Authenticated(new Claim("name", "alice")),
        ["unauthenticated"] = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "alice")]))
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
    [Fact] void should_let_the_strongest_identifier_claim_decide() => _rows["another deciding claim"].ShouldContainOnly("second");
    [Fact] void should_return_nothing_for_an_ambiguous_identifier() => _rows["ambiguous"].ShouldBeEmpty();
    [Fact] void should_return_nothing_when_differently_cased_identifiers_disagree() => _rows["differently cased"].ShouldBeEmpty();
    [Fact] void should_return_nothing_when_authenticated_identities_disagree() => _rows["disagreeing identities"].ShouldBeEmpty();
    [Fact] void should_identify_a_caller_whose_identities_agree() => _rows["agreeing identities"].ShouldContainOnly("second");
    [Fact] void should_return_nothing_for_an_identifier_only_an_unauthenticated_identity_carries() => _rows["borrowing"].ShouldBeEmpty();
    [Fact] void should_return_nothing_for_a_blank_identifier() => _rows["blank"].ShouldBeEmpty();
    [Fact] void should_not_fall_back_from_an_empty_identifier() => _rows["empty"].ShouldBeEmpty();
    [Fact] void should_return_nothing_without_an_identifier() => _rows["unidentified"].ShouldBeEmpty();
    [Fact] void should_return_nothing_to_an_unauthenticated_caller() => _rows["unauthenticated"].ShouldBeEmpty();
    [Fact] void should_let_the_owner_run_the_command() => (_withdrawals["owner"] is SemanticAccepted).ShouldBeTrue();

    [Fact]
    void should_refuse_the_command_to_everyone_else() =>
        _withdrawals.Where(withdrawal => withdrawal.Value is SemanticRejected { Category: SemanticRejectionCategory.Unauthorized })
            .Select(withdrawal => withdrawal.Key).ShouldContainOnly("other", "ambiguous", "differently cased", "disagreeing identities", "agreeing identities", "another deciding claim", "borrowing", "blank", "empty", "unidentified", "unauthenticated");

    static ClaimsPrincipal Authenticated(params Claim[] claims) => new(new ClaimsIdentity(claims, "fixture"));

    Task<SemanticExecutionResult> Execute(string command, ClaimsPrincipal caller, params (string Name, string Value)[] values) =>
        _runtime.Execute(
            _plan.Commands.Values.Single(candidate => candidate.Name == command),
            values.ToDictionary(value => value.Name, value => JsonSerializer.SerializeToElement(value.Value)),
            caller,
            new(DateTimeOffset.UtcNow, "subject", "name", "user"),
            false);
}
