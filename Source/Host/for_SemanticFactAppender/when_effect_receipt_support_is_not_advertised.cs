// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactAppender;

[PerFactSpecificationLifecycle]
public class when_effect_receipt_support_is_not_advertised : given.a_publishing_kernel
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    async Task should_warn_and_use_the_unguarded_publication_fallback(bool capabilitiesAreKnown)
    {
        Connection.CapabilitiesAreKnown = capabilitiesAreKnown;
        if (capabilitiesAreKnown)
        {
            Connection.Capabilities = [];
        }

        var logger = new WarningLog();
        var appender = new SemanticFactAppender(_client, new StageEventStoreName("Compliance"), _plan, logger);
        var delivery = new SemanticInboxDelivery("shipping", 7);
        Assert.True(await appender.Append(MixedBatch(), _occurrence, ulong.MaxValue, delivery));
        Assert.False(await appender.Replay(delivery, _occurrence));

        Assert.Single(_log);
        Assert.Single(_outbox);
        Assert.All(_appends, request => Assert.Null(request.EffectReceipt));
        Assert.Equal(1, logger.Count);
    }

    sealed class WarningLog : ILogger<SemanticFactAppender>
    {
        public int Count { get; private set; }

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                Count++;
            }
        }
    }
}
