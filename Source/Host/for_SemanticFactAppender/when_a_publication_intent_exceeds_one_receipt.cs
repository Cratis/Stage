// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using Cratis.Chronicle.Contracts.Commands;
using Cratis.Chronicle.EventSequences;
using Cratis.Specifications;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactAppender;

[PerFactSpecificationLifecycle]
public class when_a_publication_intent_exceeds_one_receipt : given.a_publishing_kernel
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    async Task should_record_all_chunks_before_committing_and_publishing(bool startupSeed)
    {
        var status = new string('x', 64 * 1024);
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

        _log.Single().Context.EventType.Id.ShouldEqual("OrderPacked");
        var commit = _appends.Single(request => request.EventSequenceId == EventSequenceId.Log).EffectReceipt!;
        commit.EffectKey.ShouldEqual("commit");
        using var manifest = JsonDocument.Parse(commit.Response!);
        manifest.RootElement.GetProperty("Version").GetInt32().ShouldEqual(2);
        var chunks = Receipts.Where(entry => entry.Key.Occurrence == commit.OccurrenceId &&
            entry.Key.Effect.StartsWith("publication-chunk:", StringComparison.Ordinal)).ToArray();
        (chunks.Length > 1).ShouldBeTrue();
        chunks.Select(entry => entry.Value).Append(commit.Response).All(value => Encoding.UTF8.GetByteCount(value!) <= 65_536).ShouldBeTrue();
        var logIndex = _kernelCalls.IndexOf($"append:{EventSequenceId.Log}");
        _kernelCalls.Take(logIndex).ShouldContainOnly([.. chunks.Select(chunk => $"receipt:{chunk.Key.Effect}")]);
        using var published = JsonDocument.Parse(_outbox.Single().Content);
        published.RootElement.GetProperty("status").GetString().ShouldEqual(status);
        logger.Warnings.ShouldBeEmpty();
    }

    [Fact]
    async Task should_not_append_or_publish_when_a_chunk_write_fails()
    {
        _failSecondChunkWrite = true;
        var error = await Catch.Exception(() => Appender.Append(MixedBatch(new string('x', 64 * 1024)), _occurrence, ulong.MaxValue));

        error.ShouldBeOfExactType<SemanticSettlementNotDispatched>();
        error!.InnerException.ShouldBeOfExactType<CommandFailed>();
        Receipts.Single().Key.Effect.StartsWith("publication-chunk:", StringComparison.Ordinal).ShouldBeTrue();
        _appends.ShouldBeEmpty();
        _log.ShouldBeEmpty();
        _outbox.ShouldBeEmpty();
    }
}
