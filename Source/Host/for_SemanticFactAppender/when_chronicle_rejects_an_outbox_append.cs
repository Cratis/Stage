// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Chronicle.EventSequences;
using Cratis.Specifications;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using ProtoBuf;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactAppender;

[PerFactSpecificationLifecycle]
public class when_chronicle_rejects_an_outbox_append : given.a_publishing_kernel
{
    enum Rejection
    {
        UnsettledOnce,
        AlwaysUnsettled,
        UnsettledWithoutReceipt,
        UnsettledNearDeadline,
        UnsettledWithAnotherError,
        UnsettledWithConstraint,
        Constraint
    }

    [Theory]
    [InlineData(false, Rejection.UnsettledOnce, 2)]
    [InlineData(true, Rejection.UnsettledOnce, 2)]
    [InlineData(false, Rejection.AlwaysUnsettled, 5)]
    [InlineData(true, Rejection.AlwaysUnsettled, 5)]
    [InlineData(false, Rejection.UnsettledWithoutReceipt, 1)]
    [InlineData(false, Rejection.UnsettledNearDeadline, 1)]
    [InlineData(false, Rejection.UnsettledWithAnotherError, 1)]
    [InlineData(false, Rejection.UnsettledWithConstraint, 1)]
    [InlineData(false, Rejection.Constraint, 1)]
    [InlineData(true, Rejection.Constraint, 1)]
    async Task should_retry_only_an_unsettled_receipt_without_repeating_the_log_append(bool restart, Rejection rejection, int expectedAttempts)
    {
        if (restart)
        {
            _failNextPublication = true;
            await Assert.ThrowsAsync<IOException>(() => Appender.Append(MixedBatch(), _occurrence, ulong.MaxValue));
        }

        if (rejection == Rejection.UnsettledWithoutReceipt)
        {
            Connection.Capabilities = [];
        }

        var clock = new AppendClock();
        var deadline = new SemanticAppendDeadline(rejection == Rejection.UnsettledNearDeadline ? clock : TimeProvider.System);
        var logger = new PublicationWarnings();
        var appender = new SemanticFactAppender(_client, new("Compliance"), _plan, logger) { AppendDeadline = deadline };
        var requests = new List<byte[]>();
        _rejectPublication = request =>
        {
            using var stream = new MemoryStream();
            Serializer.Serialize(stream, request);
            requests.Add(stream.ToArray());

            if (rejection == Rejection.UnsettledNearDeadline)
            {
                clock.Advance(TimeSpan.FromMilliseconds(14_990));
            }

            return ResponseFor(rejection, requests.Count);
        };

        var error = await Catch.Exception(() => restart
            ? SemanticChronicleRegistration.Register(_client, "Compliance", new SemanticReplayPlan(_plan), SemanticSeedPlan.Empty, seedLogger: logger)
            : appender.Append(MixedBatch(), _occurrence, ulong.MaxValue));

        Assert.Single(_appends, request => request.EventSequenceId == EventSequenceId.Log);
        Assert.Single(_log);
        Assert.Equal(expectedAttempts, requests.Count);
        Assert.All(requests.Skip(1), request => Assert.Equal(requests[0], request));
        Assert.Equal(expectedAttempts - 1 + (rejection == Rejection.UnsettledWithoutReceipt ? 1 : 0), logger.Warnings.Count);
        AssertOutcome(rejection, error);
    }

    static AppendManyResponse? ResponseFor(Rejection rejection, int attempts) => rejection switch
    {
        Rejection.UnsettledOnce when attempts > 1 => null,
        Rejection.Constraint => new()
        {
            HasConstraintViolations = true,
            ConstraintViolations = [new() { ConstraintName = "UniqueOrder", Message = "Order already exists" }]
        },
        Rejection.UnsettledWithConstraint => new()
        {
            HasErrors = true,
            Errors = ["EffectReceiptUnsettled"],
            HasConstraintViolations = true,
            ConstraintViolations = [new() { ConstraintName = "UniqueOrder", Message = "Order already exists" }]
        },
        Rejection.UnsettledWithAnotherError => new() { HasErrors = true, Errors = ["EffectReceiptUnsettled", "AppendOutcomeUnknown"] },
        _ => new() { HasErrors = true, Errors = ["EffectReceiptUnsettled"] }
    };

    void AssertOutcome(Rejection rejection, Exception? error)
    {
        if (rejection == Rejection.UnsettledOnce)
        {
            Assert.Null(error);
            Assert.Equal("OrderShipped", Assert.Single(_outbox).Context.EventType.Id);
            return;
        }

        Assert.Empty(_outbox);
        Assert.IsType(rejection == Rejection.Constraint ? typeof(ProducedEventConstraintRejected) : typeof(ProducedEventAppendRejected), error);
    }

    sealed class AppendClock : TimeProvider
    {
        long _timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _timestamp;

        internal void Advance(TimeSpan elapsed) => _timestamp += elapsed.Ticks;
    }
}
