// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Specifications;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactAppender;

[PerFactSpecificationLifecycle]
public class when_settling_a_redelivered_inbox_event : given.a_publishing_kernel
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    async Task should_publish_the_recorded_intent_even_when_no_facts_are_derived_on_redelivery(bool publicOnly)
    {
        _failNextPublication = true;
        var delivery = new SemanticInboxDelivery("shipping", 7);
        var batch = MixedBatch().Where(fact => !publicOnly || SemanticPublicEvents.IsPublished(_plan.Events[fact.EventContract])).ToArray();
        await Assert.ThrowsAsync<IOException>(() => Appender.Append(batch, _occurrence, ulong.MaxValue, delivery));

        var localFacts = publicOnly ? 0 : 1;
        var tail = publicOnly ? ulong.MaxValue : 0UL;
        _log.Count.ShouldEqual(localFacts);
        _outbox.ShouldBeEmpty();

        (await Appender.Append([], _occurrence, tail, delivery)).ShouldBeFalse();
        (await Appender.Append([], _occurrence, tail, delivery)).ShouldBeFalse();

        _log.Count.ShouldEqual(localFacts);
        using var document = JsonDocument.Parse(_outbox.Single().Content);
        document.RootElement.GetProperty("status").GetString().ShouldEqual("packed");
    }
}
