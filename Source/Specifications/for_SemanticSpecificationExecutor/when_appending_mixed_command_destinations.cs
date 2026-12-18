// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Commands;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.EventSequences;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Specifications.Commands;
using Cratis.Stage.Specifications.Types;
using NSubstitute;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_appending_mixed_command_destinations : given.a_command_only_plan
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task should_append_to_distinct_streams_without_requiring_an_action_source(bool ambiguousActionSource)
    {
        var command = _plan.Commands[_specification.When!.Command];
        var production = Assert.Single(command.Produces);
        var sourced = production with { Destination = production.Destination ?? command.Destination!.Value };
        var expectedSource = Assert.Single(_specification.ThenEvents).EventSource!;

        // Authored destinations require a scalar identity; inject a null after model validation to exercise the append boundary.
        var sourceless = production with { Destination = ambiguousActionSource ? new SemanticValueExpression(SemanticValue.Null) : null };
        command = command with { Produces = [sourced, sourceless], Destination = null };
        var specification = _specification with
        {
            When = _specification.When! with { EventSource = expectedSource with { Value = SemanticValue.Null } }
        };

        var sources = new List<EventSourceId>();
        var log = Substitute.For<IEventLog>();
        log.Append(new EventSourceId("any"), new object(), occurred: null).ReturnsForAnyArgs(call =>
        {
            sources.Add(call.Arg<EventSourceId>());
            return AppendResult.Success(CorrelationId.New(), EventSequenceNumber.First);
        });
        var types = new SemanticRuntimeTypes(_plan);
        var instance = new object();
        await using var context = new SemanticRunContext(instance.GetType(), command, specification, new(), types, log, _plan);
        var handler = Assert.Single(new SemanticCommandHandlerProvider([context]).Handlers);

        await handler.Handle(new(CorrelationId.New(), instance.GetType(), instance, [], CommandContextValues.Empty));

        Assert.Collection(sources,
            source => source.ShouldEqual(new EventSourceId(((SemanticTextValue)expectedSource.Value).Value)),
            source => source.ShouldEqual(new EventSourceId("stage:semantic-null")));
    }
}
