// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Chronicle.Contracts.Occurrences;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Specifications;
using NSubstitute;
using ProtoBuf.Grpc;
using RecordResult = Cratis.Chronicle.Contracts.Commands.CommandResult<Cratis.Chronicle.Contracts.Occurrences.RecordEffectReceiptResponse>;

namespace Cratis.Stage.Semantics.for_SemanticPublicationIntentReceipts.given;

public class intent_receipts : Specification
{
    protected const string Store = "Warehouse";
    protected const string OccurrenceId = "shipment";
    protected readonly Dictionary<(string Occurrence, string Effect), string?> _responses = [];
    protected readonly IOccurrences _occurrences = Substitute.For<IOccurrences>();

    internal SemanticPublicationIntentReceipts Receipts => new(() => _occurrences, Store, OccurrenceId);

    protected static string IntentJson(string status)
    {
        var content = JsonSerializer.Serialize(new { status });
        return new SemanticPublicationIntent(1, [new("order-1", null, "", "", "", "OrderShipped", content, [], DateTimeOffset.UnixEpoch)]).Serialize();
    }

    protected static string OversizedIntentJson()
    {
        // Place a multi-byte character across the first raw UTF-8 boundary in the stored intent.
        var template = IntentJson("STATUS");
        var offset = template.IndexOf("STATUS", StringComparison.Ordinal);
        return template.Replace("STATUS", new string('x', 47_999 - offset) + "ø€" + new string('x', 48_000), StringComparison.Ordinal);
    }

    void Establish()
    {
        _occurrences.RecordEffectReceipt(Arg.Any<RecordEffectReceiptRequest>(), Arg.Any<CallContext>()).Returns(call =>
        {
            var receipt = call.Arg<RecordEffectReceiptRequest>().EffectReceipt;
            var key = (receipt.OccurrenceId, receipt.EffectKey);
            var recorded = _responses.TryAdd(key, receipt.Response);
            return RecordResult.Success(Guid.Empty, new()
            {
                Status = recorded ? EffectReceiptStatus.Recorded : EffectReceiptStatus.AlreadyRecorded,
                Receipt = new() { Response = _responses[key] }
            });
        });
        _occurrences.GetEffectReceipt(Arg.Any<GetEffectReceiptRequest>(), Arg.Any<CallContext>()).Returns(call =>
        {
            var request = call.Arg<GetEffectReceiptRequest>();
            return QueryResult<EffectReceiptRecordResponse?>.Success(Guid.Empty, _responses.TryGetValue((request.OccurrenceId, request.EffectKey), out var response)
                ? new() { Response = response }
                : null);
        });
    }
}
