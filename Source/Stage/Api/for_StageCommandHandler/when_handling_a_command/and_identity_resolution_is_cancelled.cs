// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Api.for_StageCommandHandler.when_handling_a_command;

public class and_identity_resolution_is_cancelled : given.a_command_handler
{
    readonly CancellationToken _cancellationToken = new(canceled: true);
    Exception _error = null!;

    async Task Because()
    {
        var command = ContextFor("""{"invoiceId":"invoice"}""") with { CancellationToken = _cancellationToken };
        _error = await Catch.Exception(() => HandlerFor("invoiceId").Handle(command).AsTask());
    }

    [Fact] void should_propagate_the_request_cancellation() => ((OperationCanceledException)_error).CancellationToken.ShouldEqual(_cancellationToken);
    [Fact] void should_not_append_events() => _eventSourceId.ShouldEqual(string.Empty);
}
