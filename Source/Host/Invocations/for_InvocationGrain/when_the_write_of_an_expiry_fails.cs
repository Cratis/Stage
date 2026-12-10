// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using NSubstitute;
using Orleans.Runtime;
using Xunit;

namespace Cratis.Stage.Host.Invocations.for_InvocationGrain;

public class when_the_write_of_an_expiry_fails
{
    [Fact]
    public async Task should_expire_on_retry_instead_of_returning_a_record_that_was_never_persisted()
    {
        var state = Substitute.For<IPersistentState<InvocationState>>();
        var inner = new InvocationState { Record = new InvocationRecord("id", "cap", EffectClass.Idempotent, "digest", null!, InvocationStatus.Running, DateTimeOffset.UtcNow) };
        state.State.Returns(inner);
        var writes = 0;
        state.WriteStateAsync().Returns(_ => ++writes == 1 ? Task.FromException(new InvalidOperationException("storage")) : Task.CompletedTask);
        var grain = new InvocationGrain(state);

        await Assert.ThrowsAsync<InvalidOperationException>(() => grain.Expire("late", string.Empty));
        Assert.Equal(InvocationStatus.Running, inner.Record!.Status);

        var retried = await grain.Expire("late", string.Empty);
        Assert.Equal(InvocationStatus.Failed, retried.Status);
        Assert.Equal(2, writes);
    }
}
