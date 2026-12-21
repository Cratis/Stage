// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.Metrics;
using System.Text.Json;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Chronicle.EventSequences;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.Extensions;
using Xunit;
using AppendResult = Cratis.Chronicle.Contracts.Commands.CommandResult<Cratis.Chronicle.Contracts.Sequences.AppendManyResponse>;

namespace Cratis.Stage.Host.for_SemanticFactAppender;

[PerFactSpecificationLifecycle]
public class when_a_publication_cannot_be_recorded_in_an_intent : given.a_publishing_kernel
{
    [Theory]
    [InlineData("pii")]
    [InlineData("secret")]
    async Task should_append_and_publish_without_recording_the_payload_and_warn_for_protected_fields(string classification)
    {
        UseProtectedStatus(classification);

        const string Status = "spec-only-protected-value";
        var logger = new PublicationWarnings();
        using var telemetry = new PublicationMeasurements();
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
        telemetry.Entries.Count(entry => entry.EventType == _outbox.Single().Context.EventType.Id && entry.Value == 1).ShouldEqual(1);
        telemetry.Entries.Exists(entry => entry.EventType?.Contains(Status, StringComparison.Ordinal) == true).ShouldBeFalse();

        logger.Warnings.Single().Contains(Status, StringComparison.Ordinal).ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    async Task should_not_count_an_unpublished_batch(bool failLogAppend)
    {
        UseProtectedStatus("pii");
        if (failLogAppend)
        {
            RejectStaleLogAppend();
        }
        else
        {
            _failNextPublication = true;
        }

        using var telemetry = new PublicationMeasurements();
        var error = await Catch.Exception(() => Appender.Append(MixedBatch(), _occurrence, ulong.MaxValue));

        var expectedError = failLogAppend ? typeof(SemanticFactTailChanged) : typeof(IOException);
        var actualError = error?.GetType();
        actualError.ShouldEqual(expectedError);
        _outbox.ShouldBeEmpty();
        telemetry.Entries.ShouldBeEmpty();
    }

    [Fact]
    async Task should_count_each_event_type_once_when_retried()
    {
        UseProtectedStatus("pii");
        var facts = MixedBatch();
        SemanticFact[] batch = [.. facts, facts[^1]];
        var appender = Appender;
        using var telemetry = new PublicationMeasurements();
        await appender.Append(batch, _occurrence, ulong.MaxValue);

        RejectStaleLogAppend();
        var error = await Catch.Exception(() => appender.Append(batch, _occurrence, ulong.MaxValue));

        error.ShouldBeOfExactType<SemanticFactTailChanged>();
        _outbox.Count.ShouldEqual(2);
        var measurement = telemetry.Entries.Single();
        measurement.EventType.ShouldEqual(_outbox[0].Context.EventType.Id);
        measurement.Value.ShouldEqual(1L);
    }

    void UseProtectedStatus(string classification) =>
        _plan = compiled_plan.From($"concept ProtectedStatus : String {classification}\n" + Translations
            .Replace("orderId String identifier", "orderId String identifier\n        status ProtectedStatus", StringComparison.Ordinal)
            .Replace("orderId = orderId", "status = status", StringComparison.Ordinal)
            .Replace("event OrderPacked\n        orderId String", "event OrderPacked\n        status ProtectedStatus", StringComparison.Ordinal)
            .Replace("status String", "status ProtectedStatus", StringComparison.Ordinal)
            .Replace("status = \"packed\"", "status = status", StringComparison.Ordinal));

    void RejectStaleLogAppend() =>
        _contracts.Sequences.Configure().AppendManyForEventSources(Arg.Is<AppendManyForEventSourcesRequest>(request =>
            request.EventSequenceId == EventSequenceId.Log && request.ConcurrencyScopes != null &&
            request.ConcurrencyScopes.Any(scope => scope.Scope.ExpectsNoMatchingEvent)))
            .Returns(AppendResult.Success(Guid.Empty, new()
            {
                HasConcurrencyViolations = true,
                ConcurrencyViolations = [new() { ActualSequenceNumber = 0, ExpectedSequenceNumber = ulong.MaxValue }]
            }));

    sealed class PublicationMeasurements : IDisposable
    {
        // The meter is shared across tests; only record measurements in this spec's async flow.
        readonly AsyncLocal<bool> _inScope = new();
        readonly MeterListener _listener = new()
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == SemanticPublicationTelemetry.MeterName &&
                    instrument.Name == SemanticPublicationTelemetry.UnrecoverablePublicationsName)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            }
        };

        internal PublicationMeasurements()
        {
            _inScope.Value = true;
            _listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
            {
                if (_inScope.Value)
                {
                    KeyValuePair<string, object?>[] dimensions = [.. tags];
                    Entries.Add((value, dimensions.SingleOrDefault(tag => tag.Key == SemanticPublicationTelemetry.EventTypeTag).Value?.ToString()));
                }
            });
            _listener.Start();
        }

        internal List<(long Value, string? EventType)> Entries { get; } = [];

        public void Dispose()
        {
            _inScope.Value = false;
            _listener.Dispose();
        }
    }
}
