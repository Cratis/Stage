// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Runtime;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Api.for_StageCommandHandler.when_handling_a_command;

public class and_the_appender_supports_cancellation : given.a_command_handler
{
    readonly CancellationTokenSource _cancellation = new();
    CancellationToken _received;

    void Establish()
    {
        _appender = Substitute.For<IAppendProducedEvents, IAppendProducedEventsUnlessCancelled>();
        ((IAppendProducedEventsUnlessCancelled)_appender)
            .Append(Arg.Any<string>(), Arg.Any<IReadOnlyList<ProducedEventPayload>>(), Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _received = (CancellationToken)call[3];
                return Task.CompletedTask;
            });
    }

    async Task Because() =>
        await HandlerFor("invoiceId").Handle(ContextFor("""{"invoiceId":"invoice"}""") with { CancellationToken = _cancellation.Token });

    void Destroy() => _cancellation.Dispose();

    [Fact] void should_pass_on_the_request_cancellation() => _received.ShouldEqual(_cancellation.Token);
}
