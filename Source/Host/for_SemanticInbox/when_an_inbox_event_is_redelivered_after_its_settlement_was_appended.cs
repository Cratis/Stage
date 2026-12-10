// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.Reactors;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticFactAppender.given;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticInbox;

[PerFactSpecificationLifecycle]
public class when_an_inbox_event_is_redelivered_after_its_settlement_was_appended : a_publishing_kernel
{
    const string Translation = """
        module Integration
          feature Translation
            slice Translate TrackShipments
              direction inbound
              event ShipmentDispatched from "shipping"
                orderId String
                status Status
              event OrderDispatched
                orderId String
                status Status
              capture ShipmentTracking
                source events
                  from ShipmentDispatched
                key orderId
                append OrderDispatched
                  orderId = $.orderId
                  status = $.status
        """;

    const string Publication = """
            slice Translate PublishOrderShipped
              direction outbound
              public event OrderShipped
                status Status
              projection OrderShippedPublisher => OrderShipped
                from OrderDispatched
                  status = status
        """;

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    async Task should_append_the_capture_and_any_publication_once_even_without_a_checkpoint(bool publishes, bool publicationInterrupted)
    {
        _plan = Plan(string.Empty, publishes);
        _failNextPublication = publicationInterrupted;
        var received = InboxEvent("order-1", "shipped", 7);
        using (var runtime = new SemanticRuntime(_plan, Appender))
        {
            if (publicationInterrupted)
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => Deliver(runtime, received));
                _outbox.ShouldBeEmpty();
            }
            else
            {
                await Deliver(runtime, received);
                _outbox.Count.ShouldEqual(publishes ? 1 : 0);
            }

            _log.Single().Context.EventSourceId.ShouldEqual("order-1");
        }

        // Reconstruct the local world from the durable capture, without the earlier foreign fact or a checkpoint.
        using var restarted = new SemanticRuntime(_plan, Appender, StoredWorld());
        await Deliver(restarted, received);
        _log.Single().Context.EventType.Id.ShouldEqual("OrderDispatched");
        if (publishes)
        {
            PublishedStatus().ShouldEqual("shipped");
        }
        else
        {
            _outbox.ShouldBeEmpty();
        }

        await Deliver(restarted, InboxEvent("order-2", "shipped", 8));
        _log.Select(entry => entry.Context.EventSourceId).ShouldEqual(["order-1", "order-2"]);
        _outbox.Count.ShouldEqual(publishes ? 2 : 0);
    }

    [Fact]
    async Task should_keep_the_legacy_append_and_publication_when_the_intent_cannot_be_recorded()
    {
        _plan = Plan(" pii");
        const string Status = "protected-spec-value";
        var logger = new PublicationWarnings();
        var appender = new SemanticFactAppender(_client, new("Compliance"), _plan, logger);
        using var runtime = new SemanticRuntime(_plan, appender);
        await Deliver(runtime, InboxEvent("order-1", Status, 7));

        _log.Single().Context.EventType.Id.ShouldEqual("OrderDispatched");
        PublishedStatus().ShouldEqual(Status);
        _appends.Count.ShouldEqual(2);
        _appends.TrueForAll(request => request.EffectReceipt is null).ShouldBeTrue();
        logger.Warnings.Single().Contains(Status, StringComparison.Ordinal).ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    async Task should_settle_and_publish_an_oversized_delivery_once(bool publicationInterrupted)
    {
        _plan = Plan(string.Empty);
        _failNextPublication = publicationInterrupted;
        var status = new string('x', 64 * 1024);
        var received = InboxEvent("order-1", status, 7);
        var logger = new PublicationWarnings();
        var appender = new SemanticFactAppender(_client, new("Compliance"), _plan, logger);
        using (var runtime = new SemanticRuntime(_plan, appender))
        {
            if (publicationInterrupted)
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => Deliver(runtime, received));
                _outbox.ShouldBeEmpty();
            }
            else
            {
                await Deliver(runtime, received);
                PublishedStatus().ShouldEqual(status);
            }
        }

        var commit = Receipts.Single(entry => entry.Key.Effect == "commit");
        using var manifest = JsonDocument.Parse(commit.Value!);
        manifest.RootElement.GetProperty("Version").GetInt32().ShouldEqual(2);

        using var restarted = new SemanticRuntime(_plan, appender, StoredWorld());
        await Deliver(restarted, received);
        _log.Single().Context.EventType.Id.ShouldEqual("OrderDispatched");
        PublishedStatus().ShouldEqual(status);
        logger.Warnings.ShouldBeEmpty();
    }

    static SemanticExecutionPlan Plan(string classification, bool publishes = true) =>
        compiled_plan.From($"concept Status : String{classification}\n{Translation}\n{(publishes ? Publication : string.Empty)}");

    static ReactorEvent InboxEvent(string source, string status, ulong sequence) => new(
        EventContext.Empty with
        {
            EventSourceId = new(source),
            EventType = new("ShipmentDispatched", EventTypeGeneration.First),
            SequenceNumber = new(sequence)
        },
        new JsonObject { ["orderId"] = source, ["status"] = status },
        new Dictionary<int, string>());

    Task Deliver(SemanticRuntime runtime, ReactorEvent received) => SemanticInbox.Deliver(_plan, runtime, "shipping", received);

    string? PublishedStatus()
    {
        using var published = JsonDocument.Parse(_outbox.Single().Content);
        return published.RootElement.GetProperty("status").GetString();
    }

    SemanticWorld StoredWorld()
    {
        var appended = _log.Single();
        var contract = _plan.Events.Values.Single(contract => contract.Name == appended.Context.EventType.Id);
        using var document = JsonDocument.Parse(appended.Content);
        var values = SemanticWorldRebuilder.Values(document.RootElement, contract.Properties, _plan.Model.Application);
        return SemanticWorld.Create([new SemanticFact(contract.Id, SemanticValue.Text(appended.Context.EventSourceId), values)], []);
    }
}
