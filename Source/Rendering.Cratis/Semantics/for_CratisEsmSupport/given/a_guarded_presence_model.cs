// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_CratisEsmSupport.given;

/// <summary>Compiles a model with a presence test, whose command, query or list is guarded by a policy that reads recorded state.</summary>
internal static class a_guarded_presence_model
{
    internal const string Command = "command";
    internal const string Query = "query";
    internal const string Narrowing = "narrow";
    internal const string Negated = "not (recorded.author == CALLER)";

    public static TheoryData<string, string> Policies
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var operation in new[] { Command, Query, Narrowing })
            {
                data.Add(operation, "recorded.author == CALLER");
                data.Add(operation, Negated);
                data.Add(operation, "recorded.author == \"editor\" or recorded.author == CALLER");
            }

            return data;
        }
    }

    internal static ExecutableSemanticModel Compile(string operation, string requirement, string caller) =>
        invoice_model.Compile(Source(operation, requirement.Replace("CALLER", caller, StringComparison.Ordinal), "String"));

    internal static ExecutableSemanticModel CompileWithTime() =>
        invoice_model.Compile(Source(Query, "recorded.author == $identity.id", "Time"));

    static string Source(string operation, string requirement, string noted)
    {
        string Authorize(string candidate) => candidate == operation ? "authorize IsAuthor" : string.Empty;

        return $$"""
            policy IsAuthor
              reads Note as recorded by noteId
              require authenticated and ({{requirement}})
            module Billing
              feature Invoices
                slice StateChange AddingNotes
                  command AddNote
                    {{Authorize(Command)}}
                    noteId String identifier
                    author String
                    noted {{noted}} optional
                    produces NoteRequested
                      for noteId
                      author = author
                    produces when noted != null
                      NoteRecorded
                        for noteId
                        noted = noted
                  event NoteRequested
                    author String
                  event NoteRecorded
                    noted {{noted}}
                slice StateView Notes
                  readmodel Note
                    noteId String key
                    author String
                  projection BuildNote => Note
                    from NoteRequested
                      noteId = $eventSourceId
                      author = author
                  query NoteById => Note?
                    by noteId String
                    {{Authorize(Query)}}
                  query AllNotes => Note[]
                    {{(operation == Narrowing ? "narrow IsAuthor" : string.Empty)}}
            """;
    }
}
