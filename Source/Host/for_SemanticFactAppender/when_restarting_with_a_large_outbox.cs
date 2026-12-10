// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactAppender;

[PerFactSpecificationLifecycle]
public class when_restarting_with_a_large_outbox : given.a_publishing_kernel
{
    [Fact]
    async Task should_recover_the_pending_publication_without_needing_completed_payloads()
    {
        var publicFact = MixedBatch("untracked")[1];
        await Appender.Append([.. Enumerable.Repeat(publicFact, 101)], _occurrence);
        await Appender.Append(MixedBatch("completed"), _occurrence, ulong.MaxValue);
        _failNextPublication = true;
        await Assert.ThrowsAsync<IOException>(() => Appender.Append(MixedBatch("pending"), _occurrence, 0));

        _requirePagedOutbox = true;
        _rejectReadsOfPublishedIntents = true;
        await SemanticChronicleRegistration.Register(_client, "Compliance", _plan);

        _outbox.Select(entry => JsonSerializer.Deserialize<Dictionary<string, string>>(entry.Content)!["status"])
            .Skip(101).ShouldEqual(["completed", "pending"]);
    }
}
