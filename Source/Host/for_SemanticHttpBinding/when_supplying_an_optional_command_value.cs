// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Host.for_StageEndpointMapper.given;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHttpBinding;

public class when_supplying_an_optional_command_value : a_routed_model
{
    [Theory]
    [InlineData("String", ",\"note\":\"call back\"", "\"call back\"")]
    [InlineData("String", ",\"note\":\"\"", "\"\"")]
    [InlineData("Int", ",\"note\":0", "0")]
    [InlineData("Bool", ",\"note\":false", "false")]
    [InlineData("String[]", ",\"note\":[]", "[]")]
    [InlineData("String", ",\"note\":null", null)]
    [InlineData("Int", ",\"note\":null", null)]
    [InlineData("String", "", null)]
    [InlineData("Int", "", null)]
    public async Task should_record_the_guarded_fact_only_for_a_value(string type, string note, string? recorded)
    {
        var plan = compiled_plan.From($$"""
            module Billing
              feature Invoices
                slice StateChange AddingNotes
                  command AddNote
                    id String identifier
                    note {{type}} optional
                    produces NoteRequested
                      for id
                      id = id
                    produces when note != null
                      NoteRecorded
                        for id
                        note = note
                  event NoteRequested
                    id String
                  event NoteRecorded
                    note {{type}}
            """);
        SemanticFact[] facts = [];
        var appender = Substitute.For<IAppendSemanticFacts, ISemanticFactTail>();
        ((ISemanticFactTail)appender).Tail().Returns(ulong.MaxValue);
        appender.Append(Arg.Do<IReadOnlyList<SemanticFact>>(appended => facts = [.. appended]), Arg.Any<SemanticCommandOccurrence>()).Returns(Task.CompletedTask);

        // The legacy model supplies no read models; the semantic plan owns command binding and execution.
        MapSemanticModel(EventModelLoader.LoadFromSource("module Billing\n  feature Invoices\n    slice StateChange AddingNotes\n      command AddNote"), plan, appender);

        var (status, body, _) = await Request("POST", "/api/billing/invoices/adding-notes/add-note", $$"""{"id":"invoice-1"{{note}}}""");

        Assert.True(status == 200, body);
        facts.Select(fact => plan.Events[fact.EventContract].Name).ShouldEqual(recorded is null ? ["NoteRequested"] : ["NoteRequested", "NoteRecorded"]);
        if (recorded is not null) JsonSerializer.Serialize(SemanticJsonValues.ToObject(facts[1].Values.Single().Value)).ShouldEqual(recorded);
    }
}
