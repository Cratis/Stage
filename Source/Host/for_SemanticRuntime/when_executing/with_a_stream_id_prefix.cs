// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_executing;

public class with_a_stream_id_prefix : a_routed_runtime
{
    SemanticExecutionResult _result = null!;

    protected override string ModelSource => Source.Replace("streamId Period", "streamId Period\n    prefix \"saltEpd:\"", StringComparison.Ordinal);

    async Task Because() => _result = await Execute();

    [Fact] void should_accept_the_command() => _result.ShouldBeOfExactType<SemanticAccepted>();
    [Fact] void should_append_to_the_prefixed_id_once() => _append!.Events.Single().EventStreamId.ShouldEqual("saltEpd:2026-10");
}
