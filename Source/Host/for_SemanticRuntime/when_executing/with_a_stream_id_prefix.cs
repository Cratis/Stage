// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_executing;

public class with_a_stream_id_prefix : Specification
{
    IReadOnlyList<SemanticFact> _facts = [];
    SemanticExecutionResult _result = null!;

    async Task Because()
    {
        var plan = compiled_plan.From("""
            eventsource Booking
              identifier String
              stream Notes
                streamId String
                prefix "note:"
            module Booking
              feature Rooms
                slice StateChange Notes
                  command AddNote
                    roomId String identifier
                    text String
                    stream Booking.Notes
                      streamId = roomId
                    produces NoteAdded
                      for roomId
                      text = text
                  event NoteAdded
                    text String
            """);
        var appender = Substitute.For<IAppendSemanticFacts, ISemanticFactTail>();
        ((ISemanticFactTail)appender).Tail().Returns(ulong.MaxValue);
        appender.Append(Arg.Do<IReadOnlyList<SemanticFact>>(facts => _facts = facts), Arg.Any<SemanticCommandOccurrence>()).Returns(Task.CompletedTask);
        var payload = new Dictionary<string, JsonElement>
        {
            ["roomId"] = JsonSerializer.SerializeToElement("room-1"),
            ["text"] = JsonSerializer.SerializeToElement("Needs cleaning")
        };
        var occurrence = new SemanticCommandOccurrence(DateTimeOffset.UtcNow, "subject", "name", "user");
        var runtime = SemanticRuntimeHosting.Create(plan, appender);
        _result = await runtime.Execute(plan.Commands.Values.Single(), payload, new ClaimsPrincipal(), occurrence, false);
    }

    [Fact] void should_accept_the_command() => _result.ShouldBeOfExactType<SemanticAccepted>();
    [Fact] void should_append_to_the_prefixed_id_once() => _facts.Single().Route!.StreamId.ShouldEqual("note:room-1");
}
