// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticLiveQuery.given;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticLiveQuery;

public class when_the_subscribing_request_has_ended : a_semantic_runtime
{
    readonly HttpContextAccessor _accessor = new();
    readonly TaskCompletionSource _requestEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource<HttpContext?> _contextOfRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
    SemanticKeyedQuery _query = null!;
    HttpContext? _seen;
    SemanticExecutionResult _later = null!;

    void Establish()
    {
        _query = _runtime.Plan.Queries.Values.Single();
        ((ISemanticFactTail)_appender).Tail().Returns(_ => Tail());
    }

    async Task Because()
    {
        var live = new SemanticLiveQuery<string>((ISemanticWorldChanges)_runtime, async () => (await Query()).GetType().Name, "initial");
        await Subscribe(live);
        _requestEnded.SetResult();
        _seen = await _contextOfRead.Task.WaitAsync(TimeSpan.FromSeconds(10));
        _later = await Query();
    }

    [Fact] void should_not_read_with_the_context_of_the_request() => _seen.ShouldBeNull();
    [Fact] void should_answer_later_queries() => _later.ShouldBeOfExactType<SemanticAccepted>();
    [Fact] void should_not_fault_the_session() => ((ISemanticRuntimeStatus)_runtime).FaultReason.ShouldBeNull();

    // The context set here flows into what the subscription starts, but not back to the caller.
    async Task Subscribe(SemanticLiveQuery<string> live)
    {
        await Task.Yield();
        _accessor.HttpContext = new DefaultHttpContext();
        live.Subscribe(new a_recording_observer());
    }

    async Task<ulong> Tail()
    {
        await _requestEnded.Task;
        var context = _accessor.HttpContext;
        _contextOfRead.TrySetResult(context);

        return context is null ? ulong.MaxValue : throw new ObjectDisposedException("IFeatureCollection");
    }

    Task<SemanticExecutionResult> Query() => _runtime.Query(_query, SemanticValue.Text("3fa85f64-5717-4562-b3fc-2c963f66afa6"), new ClaimsPrincipal());
}
