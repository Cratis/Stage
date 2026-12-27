// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_querying;

/// <summary>
/// The generated application cannot narrow an observable query, so the sandbox refuses it too. Only that query is refused.
/// </summary>
public class with_a_narrow_policy_on_an_observable_query : Specification
{
    SemanticExecutionPlan _plan = null!;
    SemanticRuntimeAdmission _admission = null!;
    SemanticExecutionResult _live = null!;
    SemanticExecutionResult _snapshot = null!;

    void Establish() => _plan = compiled_plan.From("""
        policy Approved
          reads LeaveRequest as request by requestId
          require request.approved == true
        module Leave
          feature Requests
            slice StateView Requests
              event RequestSubmitted
                approved Bool
              readmodel LeaveRequest
                requestId String key
                approved Bool
              query LiveRequests => observable LeaveRequest[]
                narrow Approved
              query CurrentRequests => LeaveRequest[]
                narrow Approved
              projection LeaveRequests => LeaveRequest
                from RequestSubmitted
                  requestId = $eventSourceId
                  approved = approved
        """);

    async Task Because()
    {
        _admission = new SemanticRuntimeAdmission(_plan);
        var runtime = new a_semantic_fact_log().Runtime(_plan, SemanticWorld.Empty);
        _live = await runtime.Query(Query("LiveRequests"), SemanticValue.Null, new ClaimsPrincipal());
        _snapshot = await runtime.Query(Query("CurrentRequests"), SemanticValue.Null, new ClaimsPrincipal());
    }

    [Fact] void should_admit_the_rest_of_the_model() => _admission.Blocking.ShouldBeEmpty();
    [Fact] void should_refuse_the_observable_query() => Assert.IsType<SemanticUnsupported>(_live);
    [Fact] void should_answer_the_snapshot_query() => Assert.IsType<SemanticAccepted>(_snapshot);

    SemanticKeyedQuery Query(string name) => _plan.Queries.Values.Single(query => query.Name == name);
}
