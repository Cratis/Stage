// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Reflection;
using System.Text.Json;
using Cratis.Chronicle.EventSequences;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticPresenceTests.given;

/// <summary>Renders the slice of a command that records one event for a supplied note and another for an omitted one.</summary>
internal static class a_rendered_presence_command
{
    internal const string SuppliedAndEnabled = "note != null and enabled == true";

    internal static string Source(string type, string supplied = SuppliedAndEnabled, string constraint = "") =>
        $$"""
        concept NoteText : String
        concept NoteNumber : Int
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
                produces when {{supplied}}
                  NoteRecorded
                    for id
                    note = note
                produces when note == null
                  NoteOmitted
                    for id
              event NoteRequested
                id String
              event NoteRecorded
                note {{type}}
              event NoteOmitted
        {{constraint}}
        """;

    internal static (SemanticApplicationContext Context, LocatedSemanticSlice Slice) Locate(string source)
    {
        var model = invoice_model.Compile(source);
        var context = new SemanticApplicationContext(
            new(model, SemanticExecutionPlan.Compile(model).Plan, CratisRendering.CreateProfile("InvoiceApp", new("InvoiceApp", "Invoices")), new(ArtifactRenderScopeKind.Application, model.Application.Id)),
            new("InvoiceApp", "Invoices"));
        return (context, context.SelectedSlices().Single());
    }

    /// <summary>Writes the same application with a required note, which an admitted ESM version expresses.</summary>
    /// <param name="source">The Screenplay source.</param>
    /// <returns>The source of the twin.</returns>
    internal static string RequiredTwin(string source) => source.Replace(" optional", string.Empty, StringComparison.Ordinal)
        .Replace("note != null", "enabled == true", StringComparison.Ordinal)
        .Replace("note == null", "enabled == false", StringComparison.Ordinal);

    internal static string Render(string source)
    {
        var (context, slice) = Locate(source);
        return SemanticStateChangeArtifactRenderer.Render(slice, context).Content;
    }

    /// <summary>Finds the files of the application with the rendered slice in place.</summary>
    /// <param name="source">The Screenplay source.</param>
    /// <returns>The rendered files.</returns>
    /// <remarks>A whole application with a presence test is not planned until ESM v88 is admitted, so the twin supplies the shared files.</remarks>
    internal static RenderedFile[] Files(string source)
    {
        var plan = invoice_model.Plan(invoice_model.Compile(RequiredTwin(source)));
        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        var files = member_collision_model.Files(plan);
        files.Count(IsSlice).ShouldEqual(1);
        return [.. files.Select(file => IsSlice(file) ? file with { Content = Render(source) } : file)];
    }

    /// <summary>Binds a JSON payload to the generated command and handles it.</summary>
    /// <param name="assembly">The generated application.</param>
    /// <param name="payload">The JSON payload.</param>
    /// <returns>The recorded events.</returns>
    internal static object[] Handle(Assembly assembly, string payload)
    {
        var type = assembly.GetTypes().Single(type => type.Name == "AddNote");
        var command = JsonSerializer.Deserialize(payload, type, datetime_concept_model.Options)!;
        return [.. ((IEnumerable<EventForEventSourceId>)type.GetMethod("Handle")!.Invoke(command, [])!).Select(entry => entry.Event)];
    }

    static bool IsSlice(RenderedFile file) => file.Content.Contains("record AddNote(", StringComparison.Ordinal);
}
