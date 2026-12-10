// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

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
    [InlineData(null, false)]
    [InlineData("pii", false)]
    [InlineData("secret", false)]
    [InlineData(null, true)]
    async Task should_append_and_publish_without_recording_the_payload_and_warn(string? classification, bool startupSeed)
    {
        if (classification is not null)
        {
            _plan = compiled_plan.From($"concept ProtectedStatus : String {classification}\n" + Translations
                .Replace("orderId String identifier", "orderId String identifier\n        status ProtectedStatus", StringComparison.Ordinal)
                .Replace("orderId = orderId", "status = status", StringComparison.Ordinal)
                .Replace("event OrderPacked\n        orderId String", "event OrderPacked\n        status ProtectedStatus", StringComparison.Ordinal)
                .Replace("status String", "status ProtectedStatus", StringComparison.Ordinal)
                .Replace("status = \"packed\"", "status = status", StringComparison.Ordinal));
        }

        var status = classification is null ? new string('x', 64 * 1024) : "spec-only-protected-value";
        var logger = new PublicationWarnings();
        var batch = MixedBatch(status);
        if (startupSeed)
        {
            var seeds = new SemanticSeedPlan([new("order-1", [.. batch])], []);
            await SemanticChronicleRegistration.Register(_client, "Compliance", new SemanticReplayPlan(_plan), seeds, seedLogger: logger);
        }
        else
        {
            var services = new ServiceCollection()
                .AddSingleton(_client)
                .AddSingleton(new StageEventStoreName("Compliance"))
                .AddSingleton<ILogger<SemanticFactAppender>>(logger);
            SemanticRuntimeHosting.Add(services, _plan);
            await using var provider = services.BuildServiceProvider();
            var appender = (IAppendSemanticFactsAtTail)provider.GetRequiredService<IAppendSemanticFacts>();
            await appender.Append(batch, _occurrence, ulong.MaxValue);
        }

        _log.Select(entry => entry.Context.EventType.Id).ShouldContainOnly("OrderPacked");
        _appends.Count.ShouldEqual(2);
        _appends.TrueForAll(request => request.EffectReceipt is null).ShouldBeTrue();
        using var document = JsonDocument.Parse(_outbox.Single().Content);
        document.RootElement.GetProperty("status").GetString().ShouldEqual(status);
        var (message, fields) = logger.Warnings.Single();
        message.Contains(status, StringComparison.Ordinal).ShouldBeFalse();
        if (classification is null)
        {
            fields.Any(pair => pair.Value is int size && size > 64 * 1024).ShouldBeTrue();
        }
    }

    sealed class PublicationWarnings : ILogger<SemanticFactAppender>
    {
        internal List<(string Message, IReadOnlyList<KeyValuePair<string, object?>> Fields)> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                Warnings.Add((formatter(state, exception), (state as IEnumerable<KeyValuePair<string, object?>>)?.ToArray() ?? []));
            }
        }
    }
}
