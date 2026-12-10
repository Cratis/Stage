// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactAppender;

[PerFactSpecificationLifecycle]
public class when_a_chunk_of_a_committed_intent_is_missing : given.a_publishing_kernel
{
    [Fact]
    async Task should_fail_recovery_without_publishing_anything()
    {
        _failNextPublication = true;
        await Assert.ThrowsAsync<IOException>(() => Appender.Append(MixedBatch(new string('x', 65_537)), _occurrence, ulong.MaxValue));
        DropReceipt("publication-chunk:");

        var error = await Catch.Exception(() => SemanticChronicleRegistration.Register(_client, "Compliance", _plan));

        error.ShouldBeOfExactType<SemanticPublicationIntentUnavailable>();
        _log.Single().Context.EventType.Id.ShouldEqual("OrderPacked");
        _outbox.ShouldBeEmpty();
    }
}
