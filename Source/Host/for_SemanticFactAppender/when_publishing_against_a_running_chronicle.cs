// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Chronicle.EventSequences;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactAppender;

// Skipped unless STAGE_CHRONICLE_MONGO_CONNECTION names a Chronicle kernel.
public class when_publishing_against_a_running_chronicle : given.a_translating_application
{
    [given.PinnedKernelFact]
    public async Task should_hold_the_private_event_in_the_log_and_the_public_event_in_the_outbox_when_configured()
    {
        var name = "Stage213" + Guid.NewGuid().ToString("N");
        using var client = new ChronicleClient(new ChronicleOptions(given.PinnedKernelFactAttribute.Connection));
        await SemanticChronicleRegistration.Register(client, name, _plan);
        var packed = _plan.Events.Values.Single(contract => contract.Name == "OrderPacked");
        var shipped = _plan.Events.Values.Single(contract => contract.Name == "OrderShipped");
        await new SemanticFactAppender(client, new StageEventStoreName(name), _plan).Append(
            [
                new(packed.Id, SemanticValue.Text("order-1"), [new(packed.Properties.Single().Id, SemanticValue.Text("order-1"))]),
                new(shipped.Id, SemanticValue.Text("order-1"), [new(shipped.Properties.Single().Id, SemanticValue.Text("packed"))])
            ],
            new(DateTimeOffset.UtcNow, "caller", "Caller", "user"));
        var store = await client.GetEventStore(name);
        var accessor = (IChronicleServicesAccessor)store.Connection;
        var logTail = await Tail(accessor, name, EventSequenceId.Log);
        var outboxTail = await Tail(accessor, name, EventSequenceId.Outbox);

        Assert.Equal(0UL, logTail);
        Assert.Equal(0UL, outboxTail);
    }

    static async Task<ulong> Tail(IChronicleServicesAccessor accessor, string name, EventSequenceId sequence) =>
        (await accessor.Services.Sequences.TailSequenceNumber(new TailSequenceNumberRequest { EventStore = name, Namespace = EventStoreNamespaceName.Default, EventSequenceId = sequence })).EnsureSuccess().SequenceNumber;
}
