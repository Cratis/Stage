// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Specifications;

namespace Cratis.Stage.Semantics.for_SemanticDispatchIntents.given;

public class stored_intents : Specification
{
    protected const string Cause = "cause-secret-1";
    protected const string Reference = "dispatch-ref-secret-1";

    protected static string Content(string cause = Cause, string slot = "{\"fact\":0,\"trigger\":1,\"invocation\":2}", string reference = Reference) =>
        $"{{\"causeOccurrenceId\":\"{cause}\",\"slot\":{slot},\"dispatchRef\":\"{reference}\"}}";

    protected static AppendedEventResponse Stored(ulong sequence, string? content = null, string id = SemanticDispatchIntents.EventTypeId, uint generation = 1) => new()
    {
        Context = new()
        {
            EventType = new() { Id = id, Generation = generation },
            EventSourceId = "source",
            SequenceNumber = sequence
        },
        Content = content ?? Content()
    };
}
