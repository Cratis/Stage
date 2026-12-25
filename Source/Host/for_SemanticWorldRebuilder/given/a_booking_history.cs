// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.given;

public class a_booking_history : Specification
{
    protected const string First = "3fa85f64-5717-4562-b3fc-2c963f66afa6";
    protected const string Second = "d7772ed1-59ea-429f-8973-8ef5b8c60470";
    protected const string Third = "0b0e7a52-5717-4562-b3fc-2c963f66afa6";
    protected const string StartToEnd = "no overlap startsAt until endsAt on RoomBooked per roomId";

    protected static string At(string time, string offset = "+00:00") => $"2026-10-15T{time}:00.0000000{offset}";

    protected static AppendedEventResponse Booked(string bookingId, string startsAt, string endsAt, string roomId = "north", int minutes = 60, object? customerId = null) =>
        Stored("RoomBooked", bookingId, JsonSerializer.Serialize(new { startsAt, endsAt, minutes, roomId, customerId = customerId ?? "anna" }));

    protected static AppendedEventResponse Held(string bookingId, string heldFrom, int minutes, string room = "north") =>
        Stored("RoomHeld", bookingId, JsonSerializer.Serialize(new { heldFrom, minutes, room }));

    protected static AppendedEventResponse Cancelled(string bookingId) => Stored("BookingCancelled", bookingId, "{}");

    /// <summary>Compiles bookings guarded by one constraint, named NoDoubleBooking.</summary>
    /// <param name="type">The type of the start and the end of a booking.</param>
    /// <param name="rules">The lines of the constraint.</param>
    /// <returns>The execution plan.</returns>
    protected static SemanticExecutionPlan Plan(string type, params string[] rules) => Plan(new BookingTypes(type), rules);

    /// <summary>Compiles bookings guarded by one constraint, named NoDoubleBooking.</summary>
    /// <param name="types">The types of the properties of a booking.</param>
    /// <param name="rules">The lines of the constraint.</param>
    /// <returns>The execution plan.</returns>
    protected static SemanticExecutionPlan Plan(BookingTypes types, params string[] rules)
    {
        var source = $$"""
            concept Minutes : {{types.Minutes}}
            concept CustomerId : {{types.Customer}}
            module Work
              feature Rooms
                slice StateChange BookRoom
                  command BookRoom
                    bookingId Uuid identifier
                    startsAt {{types.Date}}
                    endsAt {{types.Date}}
                    minutes Minutes
                    roomId String
                    customerId CustomerId
                    produces RoomBooked
                      for bookingId
                      startsAt = startsAt
                      endsAt = endsAt
                      minutes = minutes
                      roomId = roomId
                      customerId = customerId
                  command HoldRoom
                    bookingId Uuid identifier
                    heldFrom {{types.Date}}
                    minutes Minutes
                    room String
                    produces RoomHeld
                      for bookingId
                      heldFrom = heldFrom
                      minutes = minutes
                      room = room
                  command CancelBooking
                    bookingId Uuid identifier
                    produces BookingCancelled
                      for bookingId
                  event RoomBooked
                    startsAt {{types.Date}}
                    endsAt {{types.Date}}
                    minutes Minutes
                    roomId String
                    customerId CustomerId
                  event RoomHeld
                    heldFrom {{types.Date}}
                    minutes Minutes
                    room String
                  event BookingCancelled
                  constraint NoDoubleBooking
                    {{string.Join("\n        ", rules)}}
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Work"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("bookings"), "bookings", "Bookings.play", source);
        var compiled = new SemanticModelCompiler().Compile("Work", SemanticDocumentSet.Create([document], catalog));
        return SemanticExecutionPlan.Compile(compiled.Value.Model).Plan!;
    }

    internal static SemanticWorld Rebuild(SemanticExecutionPlan plan, params AppendedEventResponse[] history)
    {
        foreach (var (sequenceNumber, stored) in history.Index())
        {
            stored.Context.SequenceNumber = (ulong)sequenceNumber;
        }

        return SemanticWorldRebuilder.Create(plan, history, (ulong)history.Length - 1, evidence: SemanticStorageEvidence.FromStoredSchemas(StoredSchemas(plan)));
    }

    static Dictionary<string, SemanticStoredSchema> StoredSchemas(SemanticExecutionPlan plan) => plan.Events.Values.ToDictionary(
        SemanticStoredEventNames.Of,
        contract => new SemanticStoredSchema(
            SemanticStoredSchemaState.Stored,
            SemanticDateTimeSchemas.ForStorage(JsonNode.Parse(SemanticSchemas.Schema(contract.Properties, plan.Model.Application))!.AsObject(), null)));

    static AppendedEventResponse Stored(string eventType, string bookingId, string content) => new()
    {
        Content = content,
        Context = new Cratis.Chronicle.Contracts.Sequences.EventContext
        {
            EventType = new Cratis.Chronicle.Contracts.Sequences.EventType { Id = eventType, Generation = 1 },
            EventSourceId = bookingId,
            EventSourceType = "Default",
            EventStreamType = "All",
            EventStreamId = "Default",
            Occurred = new() { Value = "2026-09-24T12:00:00.0000000+00:00" }
        }
    };

    protected sealed record BookingTypes(string Date = "DateTime", string Minutes = "Int", string Customer = "String");
}
