// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_executing;

public class with_a_stream_id_prefix : Specification
{
    IAppendSemanticFacts _appender = null!;
    SemanticExecutionResult _result = null!;
    Exception? _foreign;

    async Task Because()
    {
        var plan = compiled_plan.From("""
            eventsource Booking
              stream Notes
                streamId String
                prefix "note:"
            module Booking
              feature Rooms
                slice StateChange Notes
                  command AddNote
                    roomId String identifier
                    text String
                    produces NoteAdded
                      for roomId
                      text = text
                  event NoteAdded
                    text String
            """);
        _appender = Substitute.For<IAppendSemanticFacts, ISemanticFactTail>();
        ((ISemanticFactTail)_appender).Tail().Returns(ulong.MaxValue);
        var payload = new Dictionary<string, JsonElement>
        {
            ["roomId"] = JsonSerializer.SerializeToElement("room-1"),
            ["text"] = JsonSerializer.SerializeToElement("Needs cleaning")
        };
        var occurrence = new SemanticCommandOccurrence(DateTimeOffset.UtcNow, "subject", "name", "user");
        var runtime = SemanticRuntimeHosting.Create(plan, _appender);
        _result = await runtime.Execute(plan.Commands.Values.Single(), payload, new ClaimsPrincipal(), occurrence, false);
        _foreign = await Catch.Exception(() => ((ISemanticForeignFacts)runtime).Receive(null!, occurrence));
    }

    [Fact] void should_refuse_the_command_and_name_the_prefix() => ((SemanticUnsupported)_result).Details.ShouldContain("stream id prefix");
    [Fact] void should_refuse_a_foreign_fact() => _foreign!.Message.ShouldContain("stream id prefix");
    [Fact] void should_append_nothing() => _appender.DidNotReceiveWithAnyArgs().Append(null!, null!);
}
