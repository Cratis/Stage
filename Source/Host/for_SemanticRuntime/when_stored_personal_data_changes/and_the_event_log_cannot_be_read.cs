// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_stored_personal_data_changes;

public class and_the_event_log_cannot_be_read : a_runtime_with_personal_data
{
    Exception _refused = null!;
    SemanticExecutionResult _command = null!;
    SemanticExecutionResult _validation = null!;
    string? _fault;
    string _later = null!;

    async Task Because()
    {
        Store(0, string.Empty);
        RefuseReads();
        _clock.Advance(Interval);
        _refused = await Catch.Exception(async () => await Summaries());
        _command = await Execute("Confirm", Caller("alice"), false, ("recordId", "first"), ("note", "agreed"));
        _validation = await Execute("Confirm", Caller("alice"), true, ("recordId", "first"), ("note", "agreed"));
        _fault = Fault;
        _reader.Answer = null;
        _later = await Summaries();
    }

    [Fact] void should_refuse_the_query() => _refused.ShouldBeOfExactType<SemanticQueryUnsupported>();
    [Fact] void should_refuse_the_command() => _command.ShouldBeOfExactType<SemanticUnsupported>();
    [Fact] void should_refuse_the_validation() => _validation.ShouldBeOfExactType<SemanticUnsupported>();
    [Fact] void should_not_fault_the_session() => _fault.ShouldBeNull();
    [Fact] void should_answer_with_the_stored_values_once_it_can_be_read() => _later.ShouldEqual("first::one,second:bob:two");
}
