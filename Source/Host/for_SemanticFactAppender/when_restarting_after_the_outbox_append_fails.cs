// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactAppender;

[PerFactSpecificationLifecycle]
public class when_restarting_after_the_outbox_append_fails : given.a_publishing_kernel
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    async Task should_recover_the_publication_once(bool anotherHostPublishes, bool omitCausationProperties)
    {
        _omitCausationProperties = omitCausationProperties;
        _failNextPublication = true;
        var error = await Catch.Exception(() => Appender.Append(MixedBatch(), _occurrence, ulong.MaxValue));

        error.ShouldBeOfExactType<IOException>();
        _log.Select(entry => entry.Context.EventType.Id).ShouldContainOnly("OrderPacked");
        _outbox.ShouldBeEmpty();

        _publishDuringOutboxRead = anotherHostPublishes;
        await SemanticChronicleRegistration.Register(_client, "Compliance", _plan);
        await SemanticChronicleRegistration.Register(_client, "Compliance", _plan);

        var publication = _outbox.Single();
        publication.Context.EventType.Id.ShouldEqual("OrderShipped");
        publication.Context.EventSourceId.ShouldEqual("order-1");
        publication.Context.CausedBy.Subject.ShouldEqual(_occurrence.Subject);
        using var document = JsonDocument.Parse(publication.Content);
        document.RootElement.GetProperty("status").GetString().ShouldEqual("packed");
    }
}
