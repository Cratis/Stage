// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_querying;

public class after_a_failed_tail_read : a_semantic_runtime
{
    SemanticExecutionResult _failed = null!;
    SemanticExecutionResult _later = null!;
    Exception _readModels = null!;

    async Task Because()
    {
        var query = _runtime.Plan.Queries.Values.Single();
        var key = SemanticValue.Text("3fa85f64-5717-4562-b3fc-2c963f66afa6");
        var available = false;
        ((ISemanticFactTail)_appender).Tail().Returns(_ => available
            ? Task.FromResult(ulong.MaxValue)
            : Task.FromException<ulong>(new SemanticCommandExecutionFailed("Tail unavailable.")));
        _failed = await _runtime.Query(query, key, new ClaimsPrincipal());
        _readModels = await Catch.Exception(async () => await _runtime.ReadModels(query.ReadModel));
        available = true;
        _later = await _runtime.Query(query, key, new ClaimsPrincipal());
    }

    [Fact] void should_refuse_the_query_that_could_not_read() => _failed.ShouldBeOfExactType<SemanticUnsupported>();
    [Fact] void should_report_why_it_could_not_read() => ((SemanticUnsupported)_failed).Details.ShouldContain("Tail unavailable");
    [Fact] void should_not_present_unread_read_models_as_empty() => _readModels.ShouldBeOfExactType<SemanticQueryUnsupported>();
    [Fact] void should_answer_the_next_query() => _later.ShouldBeOfExactType<SemanticAccepted>();
    [Fact] void should_not_fault_the_session() => ((ISemanticRuntimeStatus)_runtime).FaultReason.ShouldBeNull();
}
