// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticPresenceTests.given;

/// <summary>Compiles a command that always records one fact, and a second one when a condition on its optional input holds.</summary>
internal static class a_presence_plan
{
    internal const string Requested = "NoteRequested";
    internal const string Recorded = "NoteRecorded";
    internal const string Omitted = "omitted";

    internal static string Source(string condition, string type, string mapping = "note = note") =>
        $$"""
        concept NoteText : String
        concept NoteKind : Enum
          plain
          urgent
        type Detail
          code String
        module Billing
          feature Invoices
            slice StateChange AddingNotes
              command AddNote
                id String identifier
                enabled Bool
                note {{type}} optional
                produces NoteRequested
                  for id
                  id = id
                produces when {{condition}}
                  NoteRecorded
                    for id
                    {{mapping}}
              event NoteRequested
                id String
              event NoteRecorded
                note {{type}}{{(mapping == "note = note" ? string.Empty : " optional")}}
              specification RequestsTheNote
                when AddNote
                  id = "invoice-1"
                  enabled = true
                then NoteRequested
                  id = "invoice-1"
        """;

    internal static SemanticExecutionPlan Compile(string condition, string type = "String", string mapping = "note = note")
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Billing"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "application.play", Source(condition, type, mapping));
        var compilation = new SemanticModelCompiler().Compile("Billing", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value!.Model);
        Assert.True(plan.Success, string.Join(';', plan.Issues));
        return plan.Plan!;
    }

    /// <summary>Supplies the note as JSON text, or leaves it out.</summary>
    /// <param name="plan">The compiled plan.</param>
    /// <param name="note">The JSON text of the note, or <see cref="Omitted"/>.</param>
    /// <returns>The specification with the note supplied.</returns>
    internal static SemanticSpecification With(SemanticExecutionPlan plan, string note)
    {
        var specification = plan.Specifications.Values.Single();
        if (note == Omitted) return specification;
        var property = plan.Commands.Values.Single().Properties.Single(property => property.Name == "note").Id;
        return specification with { When = specification.When! with { Values = [.. specification.When!.Values, new SemanticPropertyValue(property, Value(plan, note))] } };
    }

    internal static ImmutableArray<string> Names(SemanticExecutionPlan plan, IEnumerable<SemanticProducedEvent> productions) => [.. productions.Select(produced => plan.Events[produced.EventContract].Name)];

    /// <summary>Records what the Screenplay reference evaluator records.</summary>
    /// <param name="plan">The compiled plan.</param>
    /// <param name="specification">The specification to execute.</param>
    /// <returns>The recorded event names.</returns>
    internal static ImmutableArray<string> Reference(SemanticExecutionPlan plan, SemanticSpecification specification)
    {
        // The reference runs a complete request, in which null is what a caller that omits an optional input leaves.
        var command = plan.Commands.Values.Single();
        var supplied = specification.When!.Values;
        var values = command.Properties.Select(property => supplied.SingleOrDefault(value => value.TargetProperty == property.Id) ?? new SemanticPropertyValue(property.Id, SemanticValue.Null));
        var request = SemanticExecutionRequest.Create(command.Id, [.. values], []) with
        { Occurrence = new(DateTimeOffset.UnixEpoch, "caller", "Caller", "caller") };
        var accepted = Assert.IsType<SemanticAccepted>(new SemanticEvaluator().Execute(plan, SemanticWorld.Empty, request));
        return [.. accepted.Facts.Select(fact => plan.Events[fact.EventContract].Name)];
    }

    static SemanticValue Value(SemanticExecutionPlan plan, string note) => note switch
    {
        "null" => SemanticValue.Null,
        "true" or "false" => SemanticValue.Boolean(note == "true"),
        "[]" => SemanticValue.Array([]),
        "[\"a\"]" => SemanticValue.Array([SemanticValue.Text("a")]),
        "{}" => new SemanticCompositeValue([new(plan.Model.Application.Types.Single().Properties.Single().Id, SemanticValue.Text("a"))]),
        ['"', .. var text, '"'] => SemanticValue.Text(text),
        _ => SemanticValue.Number(decimal.Parse(note, System.Globalization.CultureInfo.InvariantCulture))
    };
}
