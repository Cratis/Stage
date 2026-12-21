// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Runtime;
using Xunit;

namespace Cratis.Stage.Api.for_StageCommandHandler.when_handling_a_command;

public class and_the_request_is_cancelled_during_identity_resolution : given.a_command_handler
{
    readonly CancellationTokenSource _cancellation = new();
    readonly TaskCompletionSource _resolving = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource<StageIdentityDetails> _resolution = new(TaskCreationOptions.RunContinuationsAsynchronously);
    Exception _error = null!;

    void Establish() => _identity = new SuspendedIdentity(_resolving, _resolution.Task);

    async Task Because()
    {
        var command = ContextFor("""{"invoiceId":"invoice"}""") with { CancellationToken = _cancellation.Token };
        var handling = HandlerFor("invoiceId").Handle(command).AsTask();
        await _resolving.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await _cancellation.CancelAsync();
        _resolution.SetResult(new StageIdentityDetails(new Dictionary<string, string>()));
        _error = await Catch.Exception(() => handling);
    }

    void Destroy() => _cancellation.Dispose();

    [Fact] void should_propagate_the_request_cancellation() => ((OperationCanceledException)_error).CancellationToken.ShouldEqual(_cancellation.Token);
    [Fact] void should_not_append_events() => _eventSourceId.ShouldEqual(string.Empty);

    sealed class SuspendedIdentity(TaskCompletionSource resolving, Task<StageIdentityDetails> resolution) : IProvideStageIdentity, IResolveStageIdentity
    {
        public IReadOnlyDictionary<string, string> Current() => new Dictionary<string, string>();

        public ValueTask<StageIdentityDetails> Resolve(CancellationToken cancellationToken)
        {
            resolving.SetResult();
            return new(resolution);
        }
    }
}
