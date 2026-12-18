// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.given;

public class a_history_with_dispatch_intents : a_rebuildable_world
{
    protected const string SecondProjectId = "4fa85f64-5717-4562-b3fc-2c963f66afa6";

    protected AppendedEventResponse Intent(ulong sequence, string id = SemanticDispatchIntents.EventTypeId, uint generation = 1, string content = "{\"unreadable\":true}") => new()
    {
        Context = new()
        {
            EventType = new() { Id = id, Generation = generation },
            EventSourceId = "intent-source",
            SequenceNumber = sequence,
            EventSourceType = "Default",
            EventStreamType = "All",
            EventStreamId = "Default",
            Occurred = new() { Value = "2026-09-24T12:00:00.0000000+00:00" }
        },
        Content = content
    };

    protected AppendedEventResponse Second(ulong sequence) => new()
    {
        Context = new()
        {
            EventType = _event.Context.EventType,
            EventSourceId = SecondProjectId,
            SequenceNumber = sequence,
            EventSourceType = "Default",
            EventStreamType = "All",
            EventStreamId = "Default",
            Occurred = new() { Value = "2026-09-24T12:00:00.0000000+00:00" },
            Tags = _event.Context.Tags
        },
        Content = JsonSerializer.Serialize(new Dictionary<string, string> { ["projectId"] = SecondProjectId, ["name"] = "Other" })
    };

    protected static string[] Shape(SemanticWorld world) =>
        [.. world.Facts.Select(fact => $"{fact.EventContract}|{string.Join(',', fact.Values.Select(value => value.Value))}")];
}
