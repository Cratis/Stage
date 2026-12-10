// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactAppender;

public class when_redelivering_a_settlement_against_the_pinned_kernel : given.a_translating_application
{
    [Fact]
    public async Task should_recognize_the_committed_delivery_without_appending_facts_when_configured()
    {
        var address = Environment.GetEnvironmentVariable("STAGE_CHRONICLE_MONGO_CONNECTION");
        if (string.IsNullOrWhiteSpace(address))
        {
            return;
        }

        var name = $"StageSettlement{Guid.NewGuid():N}";
        using var client = new ChronicleClient(new ChronicleOptions(address));
        await SemanticChronicleRegistration.Register(client, name, _plan);
        var delivery = new SemanticInboxDelivery("shipping", 7);
        var occurrence = new SemanticCommandOccurrence(DateTimeOffset.UtcNow, "caller", "Caller", "user");
        var appender = new SemanticFactAppender(client, new StageEventStoreName(name), _plan);
        Assert.True(await appender.Append([], occurrence, ulong.MaxValue, delivery));

        // The log can advance after the checkpoint was lost. Replaying the receipt must not write a fact.
        var localFact = Assert.Single(MixedBatch(), fact => !SemanticPublicEvents.IsPublished(_plan.Events[fact.EventContract]));
        await appender.Append([localFact], occurrence, ulong.MaxValue);
        Assert.True(await appender.Replay(delivery, occurrence));
        Assert.Equal(0UL, await appender.Tail());
    }
}
