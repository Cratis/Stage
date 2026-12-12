// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.Metrics;
using System.Text.Json;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactAppender;

[PerFactSpecificationLifecycle]
public class when_a_publication_cannot_be_recorded_in_an_intent : given.a_publishing_kernel
{
    [Theory]
    [InlineData("pii")]
    [InlineData("secret")]
    async Task should_append_and_publish_without_recording_the_payload_and_warn_for_protected_fields(string classification)
    {
        _plan = compiled_plan.From($"concept ProtectedStatus : String {classification}\n" + Translations
            .Replace("orderId String identifier", "orderId String identifier\n        status ProtectedStatus", StringComparison.Ordinal)
            .Replace("orderId = orderId", "status = status", StringComparison.Ordinal)
            .Replace("event OrderPacked\n        orderId String", "event OrderPacked\n        status ProtectedStatus", StringComparison.Ordinal)
            .Replace("status String", "status ProtectedStatus", StringComparison.Ordinal)
            .Replace("status = \"packed\"", "status = status", StringComparison.Ordinal));

        const string Status = "spec-only-protected-value";
        var logger = new PublicationWarnings();
        var counted = new List<(long Value, string? EventType)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == SemanticPublicationTelemetry.MeterName) meterListener.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            lock (counted) counted.Add((value, tags.ToArray().SingleOrDefault(tag => tag.Key == SemanticPublicationTelemetry.EventTypeTag).Value?.ToString()));
        });
        listener.Start();
        var batch = MixedBatch(Status);
        var services = new ServiceCollection()
            .AddSingleton(_client)
            .AddSingleton(new StageEventStoreName("Compliance"))
            .AddSingleton<ILogger<SemanticFactAppender>>(logger);
        SemanticRuntimeHosting.Add(services, _plan);
        await using var provider = services.BuildServiceProvider();
        var appender = (IAppendSemanticFactsAtTail)provider.GetRequiredService<IAppendSemanticFacts>();
        await appender.Append(batch, _occurrence, ulong.MaxValue);

        _log.Select(entry => entry.Context.EventType.Id).ShouldContainOnly("OrderPacked");
        _appends.Count.ShouldEqual(2);
        _appends.TrueForAll(request => request.EffectReceipt is null).ShouldBeTrue();
        using var document = JsonDocument.Parse(_outbox.Single().Content);
        document.RootElement.GetProperty("status").GetString().ShouldEqual(Status);
        lock (counted)
        {
            counted.Count(entry => entry.EventType == _outbox.Single().Context.EventType.Id && entry.Value == 1).ShouldEqual(1);
            counted.Exists(entry => entry.EventType?.Contains(Status, StringComparison.Ordinal) == true).ShouldBeFalse();
        }

        logger.Warnings.Single().Contains(Status, StringComparison.Ordinal).ShouldBeFalse();
    }
}
