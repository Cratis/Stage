// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticProductionConditions;

public class when_testing_presence
{
    [Theory]
    [InlineData("String", "", true)]
    [InlineData("String", null, false)]
    [InlineData("Date", "2026-01-01", true)]
    [InlineData("Date", null, false)]
    public void should_take_the_guarded_production_only_for_a_supplied_value(string type, string? note, bool supplied)
    {
        var plan = Compile(type);
        var command = plan.Commands.Values.Single();
        var property = command.Properties.Single(property => property.Name == "note").Id;
        var authored = plan.Specifications.Values.Single().When!;
        var explicitly = authored with { Values = [.. authored.Values, new(property, note is null ? SemanticValue.Null : SemanticValue.Text(note))] };

        Names(plan, SemanticProductionConditions.Taken(command, explicitly, plan.Model.Application)).ShouldEqual(supplied ? ["NoteRequested", "NoteRecorded"] : ["NoteRequested"]);
        Names(plan, SemanticProductionConditions.Taken(command, authored, plan.Model.Application)).ShouldEqual(["NoteRequested"]);
    }

    static string[] Names(SemanticExecutionPlan plan, IEnumerable<SemanticProducedEvent> productions) => [.. productions.Select(produced => plan.Events[produced.EventContract].Name)];

    static SemanticExecutionPlan Compile(string type)
    {
        var source = $$"""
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
                  specification RequestsTheNote
                    when AddNote
                      id = "invoice-1"
                    then NoteRequested
                      id = "invoice-1"
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Billing"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "application.play", source);
        var compilation = new SemanticModelCompiler().Compile("Billing", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value!.Model);
        Assert.True(plan.Success, string.Join(';', plan.Issues));
        return plan.Plan!;
    }
}
